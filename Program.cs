using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<JsonDataStore>();
builder.Services.AddEndpointsApiExplorer();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/medicines", async (JsonDataStore store, string? search) =>
{
    var medicines = await store.GetMedicinesAsync();

    if (!string.IsNullOrWhiteSpace(search))
    {
        medicines = medicines
            .Where(m => m.FullName.Contains(search, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    return Results.Ok(medicines.OrderBy(m => m.FullName).ToList());
});

app.MapPost("/api/medicines", async (JsonDataStore store, MedicineRequest request) =>
{
    var validationError = ValidateMedicine(request);
    if (validationError is not null)
    {
        return Results.BadRequest(new { message = validationError });
    }

    var medicine = new Medicine
    {
        Id = Guid.NewGuid(),
        FullName = request.FullName.Trim(),
        Notes = request.Notes?.Trim() ?? string.Empty,
        ExpiryDate = request.ExpiryDate.Date,
        Quantity = request.Quantity,
        Price = decimal.Round(request.Price, 2),
        Brand = request.Brand.Trim()
    };

    await store.AddMedicineAsync(medicine);
    return Results.Created($"/api/medicines/{medicine.Id}", medicine);
});

app.MapGet("/api/sales", async (JsonDataStore store) =>
{
    var sales = await store.GetSalesAsync();
    return Results.Ok(sales.OrderByDescending(s => s.SoldAt).ToList());
});

app.MapPost("/api/sales", async (JsonDataStore store, SaleRequest request) =>
{
    if (request.MedicineId == Guid.Empty)
    {
        return Results.BadRequest(new { message = "Select a medicine." });
    }

    if (request.QuantitySold <= 0)
    {
        return Results.BadRequest(new { message = "Sale quantity must be greater than zero." });
    }

    var result = await store.RecordSaleAsync(request.MedicineId, request.QuantitySold);
    return result switch
    {
        SaleResult.Success sale => Results.Created($"/api/sales/{sale.Sale.Id}", sale.Sale),
        SaleResult.NotFound => Results.NotFound(new { message = "Medicine was not found." }),
        SaleResult.InsufficientStock stock => Results.BadRequest(new
        {
            message = $"Only {stock.AvailableQuantity} item(s) are available in stock."
        }),
        _ => Results.BadRequest()
    };
});

app.MapFallbackToFile("index.html");

app.Run();

static string? ValidateMedicine(MedicineRequest request)
{
    if (string.IsNullOrWhiteSpace(request.FullName))
    {
        return "Medicine full name is required.";
    }

    if (string.IsNullOrWhiteSpace(request.Brand))
    {
        return "Brand is required.";
    }

    if (request.Quantity < 0)
    {
        return "Quantity cannot be negative.";
    }

    if (request.Price < 0)
    {
        return "Price cannot be negative.";
    }

    return null;
}

public sealed record MedicineRequest(
    string FullName,
    string? Notes,
    DateTime ExpiryDate,
    int Quantity,
    decimal Price,
    string Brand);

public sealed record SaleRequest(Guid MedicineId, int QuantitySold);

public sealed class Medicine
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTime ExpiryDate { get; set; }
    public int Quantity { get; set; }
    public decimal Price { get; set; }
    public string Brand { get; set; } = string.Empty;
}

public sealed class SaleRecord
{
    public Guid Id { get; set; }
    public Guid MedicineId { get; set; }
    public string MedicineName { get; set; } = string.Empty;
    public int QuantitySold { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TotalPrice { get; set; }
    public DateTime SoldAt { get; set; }
}

public abstract record SaleResult
{
    public sealed record Success(SaleRecord Sale) : SaleResult;
    public sealed record InsufficientStock(int AvailableQuantity) : SaleResult;
    public sealed record NotFound : SaleResult;
}

public sealed class JsonDataStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly string dataFilePath;
    private readonly SemaphoreSlim gate = new(1, 1);

    public JsonDataStore(IWebHostEnvironment environment)
    {
        var dataDirectory = Path.Combine(environment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDirectory);
        dataFilePath = Path.Combine(dataDirectory, "pharmacy-data.json");
    }

    public async Task<List<Medicine>> GetMedicinesAsync()
    {
        await gate.WaitAsync();
        try
        {
            var data = await ReadDataAsync();
            return data.Medicines;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task AddMedicineAsync(Medicine medicine)
    {
        await gate.WaitAsync();
        try
        {
            var data = await ReadDataAsync();
            data.Medicines.Add(medicine);
            await WriteDataAsync(data);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<List<SaleRecord>> GetSalesAsync()
    {
        await gate.WaitAsync();
        try
        {
            var data = await ReadDataAsync();
            return data.Sales;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<SaleResult> RecordSaleAsync(Guid medicineId, int quantitySold)
    {
        await gate.WaitAsync();
        try
        {
            var data = await ReadDataAsync();
            var medicine = data.Medicines.FirstOrDefault(m => m.Id == medicineId);

            if (medicine is null)
            {
                return new SaleResult.NotFound();
            }

            if (medicine.Quantity < quantitySold)
            {
                return new SaleResult.InsufficientStock(medicine.Quantity);
            }

            medicine.Quantity -= quantitySold;

            var sale = new SaleRecord
            {
                Id = Guid.NewGuid(),
                MedicineId = medicine.Id,
                MedicineName = medicine.FullName,
                QuantitySold = quantitySold,
                UnitPrice = medicine.Price,
                TotalPrice = decimal.Round(medicine.Price * quantitySold, 2),
                SoldAt = DateTime.UtcNow
            };

            data.Sales.Add(sale);
            await WriteDataAsync(data);

            return new SaleResult.Success(sale);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<PharmacyData> ReadDataAsync()
    {
        if (!File.Exists(dataFilePath))
        {
            var seededData = CreateSeedData();
            await WriteDataAsync(seededData);
            return seededData;
        }

        await using var stream = File.OpenRead(dataFilePath);
        return await JsonSerializer.DeserializeAsync<PharmacyData>(stream, JsonOptions) ?? new PharmacyData();
    }

    private async Task WriteDataAsync(PharmacyData data)
    {
        await using var stream = File.Create(dataFilePath);
        await JsonSerializer.SerializeAsync(stream, data, JsonOptions);
    }

    private static PharmacyData CreateSeedData() => new()
    {
        Medicines =
        [
            new Medicine
            {
                Id = Guid.NewGuid(),
                FullName = "Paracetamol 500 mg Tablet",
                Notes = "For fever and mild pain.",
                ExpiryDate = DateTime.Today.AddDays(18),
                Quantity = 45,
                Price = 2.50m,
                Brand = "ABC Health"
            },
            new Medicine
            {
                Id = Guid.NewGuid(),
                FullName = "Amoxicillin 250 mg Capsule",
                Notes = "Prescription antibiotic.",
                ExpiryDate = DateTime.Today.AddMonths(8),
                Quantity = 8,
                Price = 7.75m,
                Brand = "MediLabs"
            },
            new Medicine
            {
                Id = Guid.NewGuid(),
                FullName = "Cetirizine 10 mg Tablet",
                Notes = "Antihistamine.",
                ExpiryDate = DateTime.Today.AddMonths(16),
                Quantity = 60,
                Price = 1.25m,
                Brand = "CarePlus"
            }
        ]
    };
}

public sealed class PharmacyData
{
    public List<Medicine> Medicines { get; set; } = [];
    public List<SaleRecord> Sales { get; set; } = [];
}
