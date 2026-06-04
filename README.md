# ABC Pharmacy Medicine Inventory

Single Page Application built with ASP.NET Core Web API and plain JavaScript.

## Features

- View medicines in a grid.
- Add medicine details with full name, notes, expiry date, quantity, price, and brand.
- Search medicines by full name.
- Highlight medicines expiring in less than 30 days with a red background.
- Highlight medicines with stock quantity below 10 with a yellow background.
- Record medicine sales and automatically reduce stock quantity.
- Store all medicine and sale records in `App_Data/pharmacy-data.json` on the server.

## Run

From the solution folder:

```powershell
dotnet run --project MyConsoleApp
```

Open the URL shown in the terminal, usually:

```text
http://localhost:5000
```

or

```text
https://localhost:5001
```
