const medicineRows = document.querySelector("#medicineRows");
const medicineForm = document.querySelector("#medicineForm");
const saleForm = document.querySelector("#saleForm");
const saleMedicineSelect = saleForm.elements.medicineId;
const salesList = document.querySelector("#salesList");
const searchInput = document.querySelector("#searchInput");
const refreshButton = document.querySelector("#refreshButton");
const inventoryCount = document.querySelector("#inventoryCount");
const message = document.querySelector("#message");

let medicines = [];
let messageTimer;

const currency = new Intl.NumberFormat("en-US", {
    style: "currency",
    currency: "USD"
});

const dateFormat = new Intl.DateTimeFormat("en-US", {
    year: "numeric",
    month: "short",
    day: "2-digit"
});

async function loadAll() {
    await Promise.all([loadMedicines(), loadSales()]);
}

async function loadMedicines() {
    const query = searchInput.value.trim();
    const response = await fetch(`/api/medicines${query ? `?search=${encodeURIComponent(query)}` : ""}`);
    medicines = await response.json();
    renderMedicines();
    renderMedicineOptions();
}

async function loadSales() {
    const response = await fetch("/api/sales");
    const sales = await response.json();
    renderSales(sales);
}

function renderMedicines() {
    medicineRows.innerHTML = "";
    inventoryCount.textContent = `${medicines.length} medicine${medicines.length === 1 ? "" : "s"} found`;

    if (medicines.length === 0) {
        medicineRows.innerHTML = `<tr><td colspan="5">No medicines match the current search.</td></tr>`;
        return;
    }

    for (const medicine of medicines) {
        const row = document.createElement("tr");
        row.className = getRowClass(medicine);
        row.innerHTML = `
            <td>${escapeHtml(medicine.fullName)}</td>
            <td>${escapeHtml(medicine.brand)}</td>
            <td>${dateFormat.format(new Date(medicine.expiryDate))}</td>
            <td>${medicine.quantity}</td>
            <td>${currency.format(medicine.price)}</td>
        `;
        medicineRows.append(row);
    }
}

function renderMedicineOptions() {
    saleMedicineSelect.innerHTML = "";

    for (const medicine of medicines) {
        const option = document.createElement("option");
        option.value = medicine.id;
        option.textContent = `${medicine.fullName} (${medicine.quantity} in stock)`;
        option.disabled = medicine.quantity <= 0;
        saleMedicineSelect.append(option);
    }

    if (medicines.length === 0) {
        const option = document.createElement("option");
        option.textContent = "No medicines available";
        option.value = "";
        saleMedicineSelect.append(option);
    }
}

function renderSales(sales) {
    salesList.innerHTML = "";

    if (sales.length === 0) {
        salesList.textContent = "No sales recorded yet.";
        return;
    }

    for (const sale of sales.slice(0, 8)) {
        const item = document.createElement("div");
        item.className = "sale-item";
        item.innerHTML = `
            <strong>${escapeHtml(sale.medicineName)}</strong>
            <span>${sale.quantitySold} sold - ${currency.format(sale.totalPrice)} - ${dateFormat.format(new Date(sale.soldAt))}</span>
        `;
        salesList.append(item);
    }
}

function getRowClass(medicine) {
    const expiryDate = new Date(medicine.expiryDate);
    const today = new Date();
    today.setHours(0, 0, 0, 0);

    const daysToExpiry = Math.ceil((expiryDate - today) / 86400000);
    const classes = [];

    if (daysToExpiry < 30) {
        classes.push("expiring");
    }

    if (medicine.quantity < 10) {
        classes.push("low-stock");
    }

    return classes.join(" ");
}

medicineForm.addEventListener("submit", async event => {
    event.preventDefault();

    const formData = new FormData(medicineForm);
    const payload = {
        fullName: formData.get("fullName"),
        notes: formData.get("notes"),
        expiryDate: formData.get("expiryDate"),
        quantity: Number(formData.get("quantity")),
        price: Number(formData.get("price")),
        brand: formData.get("brand")
    };

    const saved = await saveJson("/api/medicines", payload, "Medicine added.");
    if (saved) {
        medicineForm.reset();
        await loadAll();
    }
});

saleForm.addEventListener("submit", async event => {
    event.preventDefault();

    const formData = new FormData(saleForm);
    const payload = {
        medicineId: formData.get("medicineId"),
        quantitySold: Number(formData.get("quantitySold"))
    };

    const saved = await saveJson("/api/sales", payload, "Sale recorded.");
    if (saved) {
        saleForm.reset();
        saleForm.elements.quantitySold.value = 1;
        await loadAll();
    }
});

refreshButton.addEventListener("click", loadAll);
searchInput.addEventListener("input", debounce(loadMedicines, 220));

async function saveJson(url, payload, successMessage) {
    const response = await fetch(url, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(payload)
    });

    if (!response.ok) {
        const error = await response.json().catch(() => ({ message: "Request failed." }));
        showMessage(error.message ?? "Request failed.");
        return false;
    }

    showMessage(successMessage);
    return true;
}

function showMessage(text) {
    clearTimeout(messageTimer);
    message.textContent = text;
    message.classList.add("visible");
    messageTimer = setTimeout(() => message.classList.remove("visible"), 2800);
}

function debounce(callback, delay) {
    let timer;
    return (...args) => {
        clearTimeout(timer);
        timer = setTimeout(() => callback(...args), delay);
    };
}

function escapeHtml(value) {
    return String(value)
        .replaceAll("&", "&amp;")
        .replaceAll("<", "&lt;")
        .replaceAll(">", "&gt;")
        .replaceAll('"', "&quot;")
        .replaceAll("'", "&#039;");
}

loadAll().catch(error => showMessage(error.message));
