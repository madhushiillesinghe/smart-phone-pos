# PhonePOS: Mobile Phone Shop POS (v1.0, offline)

A Point of Sale, inventory and service system for a **mobile phone and accessories shop**.

* **Language / UI:** C# with .NET 10 Windows Forms. Modern flat design: white side menu with icons, rounded cards and buttons.
* **Database:** **SQLite**, one file on the shop PC. It works **100 % offline**; there's no SQL Server or MySQL to install.
* **NuGet package:** only `Microsoft.Data.Sqlite`. Charts, PDF and Excel export are built in, so there are no paid libraries or licence keys.
* **Phone shop features:** **IMEI tracking** for every phone (GRN → stock → sale → warranty → repair), an **IMEI / Warranty Check** screen, **phone repairs**, **installment** sales, **IMEI barcode stickers**, plus the full POS, stock, supplier, customer and report system.

---

## 1. What you need

| Item | Notes |
|---|---|
| Windows 10 / 11 | |
| **Visual Studio 2026** (or VS 2022 17.14+ with the .NET 10 SDK) | Workload: *.NET desktop development* |
| Internet **once** | Only the first time you open the project, so Visual Studio can download the SQLite package. After that it works offline. |

---

## 2. First run

1. Unzip to a simple folder, for example `C:\Projects\PhonePOS`. (If Windows blocks it: right-click the zip → Properties → **Unblock**.)
2. Open **`PhonePOS.sln`** in Visual Studio and press **F5**. On the first start the app:
   * creates the database `Documents\PhonePOS\PhonePOS.db`
   * creates all tables and default data: phone **categories** (Mobile Phones, Tablets, Chargers, Cables, Back Covers…), **brands** (Apple, Samsung, Xiaomi, Redmi, Oppo, Vivo…) and the Walk-in customer
   * creates the default users and makes the first automatic backup
3. Log in:

| Login tab | Username | Password |
|---|---|---|
| **Admin Login** | `admin` | `admin123` |
| **Cashier Login** | `cashier` | `cashier123` |

> ⚠️ Change both passwords straight away in **User Management**.

### Shop details and logo (AB MART)
Already set up from your phone-pos project:

| Setting | Value |
|---|---|
| Shop name | **AB MART** |
| Address | New Shopping Complex, Gallinda, Thalgaswala |
| Phone | 077 3800 440 / 077 3800 460 |
| Logo | the **AB** logo: colour on the login screen and the side menu, black-and-white on receipts |
| Receipt last line | Cloudnex Soft Solution : 071 3343 902 / 071 4343 902 |

The receipt prints: logo → shop name → address → phone → invoice → items (IMEI + warranty) → totals → footer → **invoice-number barcode** → software line.

Change any of these in **Shop Settings** (Admin): shop name, address, phone, footer, software line, **Change Logo...** (any PNG/JPG; it is copied to `Documents\PhonePOS\logo.png`) or **Use Default (AB)**, and the tick boxes for printing the logo / barcode. They are saved in `appsettings.json` next to the .exe.

### Dummy / demo data (optional, built in)
One click fills an empty database with a realistic shop:

| What | Amount |
|---|---|
| Products | 34: 18 phones / tablets / watches (every unit has an IMEI) and 16 accessories & spare parts |
| Customers / suppliers | 14 customers (some with credit limits) and 4 suppliers |
| Users | admin, cashier, **nadeesha / nadeesha123** (cashier), **ruwan / ruwan123** (technician) |
| History (last 90 days, up to today) | ~600 sales with Cash, Card, QR Pay, Bank Transfer, Credit and Installment; ~40 GRNs with IMEIs; installment plans with paid and **overdue** months; ~55 repair jobs in every status (some under warranty); credit repayments, supplier payments, a purchase return, monthly expenses (rent, salaries, bills) and a held bill |

So the dashboard charts, Sales History, all reports, the bell alerts, Installments, Repairs and IMEI / Warranty Check have data straight away. Dates are always relative to **today**.

* **First start:** when a new empty database is created, the app asks **"Load DUMMY data for testing?"**. Choose **Yes** to try the system, **No** for the real shop.
* **Later:** Shop Settings → **Database & Backup** → **Load Demo Data**. It only works on an **empty** database (no products yet), so it never mixes with real data.
* **Try it beside your real data:** Database & Backup → **Browse** → type a new file name (e.g. `PhonePOS_Demo.db`) → **Save Settings** → **Load Demo Data**. Switch back the same way.

(`Database/02_SampleData.sql` holds only the first 10 products, for running by hand in DB Browser for SQLite.)

---

## 3. How IMEI tracking works

Every product has a **Track IMEI** tick box. Phones, tablets and smart watches get it ticked automatically (with a 12-month warranty); accessories don't.

| Step | What happens |
|---|---|
| **Products** | Create the phone model (brand, model, RAM, storage, color, warranty months, prices). **Auto** builds the name, e.g. *Samsung Galaxy A25 8GB/256GB Blue Black*. Stock of an IMEI product is the number of phones (IMEIs) in stock. |
| **Stock on the Products screen** | Type **Current Stock** and Save / Update. For a phone the app asks for the **IMEI of each phone added**, or (stock lowered) **which phones to remove**. Or select a product and press **Add Stock** → quantity → IMEIs. Ticking IMEI on a product that already has stock asks the IMEIs of those phones. |
| **Opening stock** | Also possible: Products → **IMEI Units** → **Add Opening Stock** → scan the IMEIs (one per line). |
| **GRN** | Add the phone with qty 3 → an IMEI box opens → scan the 3 IMEIs. Dual-SIM: `IMEI1/IMEI2` on one line. Duplicates (in the GRN or already in the system) are refused; non-Luhn IMEIs get a warning. |
| **POS** | **Scan the IMEI** (IMEI 1 or 2) in the search box → that exact phone is added. Or pick the model → choose the IMEI from the list. Each phone is its own bill line (qty 1). The phone is marked **Sold** when the sale is saved; its own purchase cost is used for profit. |
| **Invoice** | Prints the **IMEI** and **"Warranty 12 months – until dd/MM/yyyy"** under each phone. |
| **Hold / Recall** | Held bills keep the IMEI. If that phone is sold at another counter meanwhile, it is dropped from the held bill with a message. |
| **Purchase Return** | Pick the IMEIs to send back (optionally only from one GRN). They are marked **Returned**. |
| **IMEI Units screen** | Every phone of a model with status, GRN, invoice, customer. **Correct IMEI** (typing mistake) and **Remove from Stock** (lost / damaged, logged as an adjustment). |
| **Stickers** | Products → **Print Sticker** → Barcode **IMEI – one per phone in stock**, or the product SKU for accessories. |

### IMEI / Warranty Check (menu)
Scan any IMEI to see its **full history**: received (GRN, supplier, cost), sold (invoice, customer, price), **UNDER WARRANTY / EXPIRED** with days left, repair jobs, and returns to the supplier. Partial IMEIs list all matching phones. **Reprint Invoice** is one click away.

---

## 4. Screens

| # | Screen | Notes |
|---|---|---|
| 01 | **Login** | Separate **Cashier** and **Admin** tabs; role must match. PBKDF2 hashing; closes after 5 wrong attempts. |
| 02 | **User Management** | Auto User ID, roles, Save / Update / Delete / Search. |
| 03 | **Dashboard** | 10 cards with icons and 6 charts (sales trend, top products, payment methods…). Click a card to open the screen. |
| 04 | **Products** | Phone fields, 3 prices, warranty, location, IMEI tracking, **IMEI Units**, View Details, Print Sticker. |
| 05 | **Suppliers** | Payable balance, **Pay Supplier**, history. |
| 06 | **GRN** | Supplier, product search, IMEI entry for phones; saving adds stock + units and updates prices. |
| 07 | **POS / Sales** | See section 5. |
| 08 | **Customers** | Credit limit, outstanding balance, loyalty points, **Receive Payment**, history (with IMEIs bought). |
| 09 | **Reports** | Sales, Purchase, Profit, Best Selling, Stock & Slow Moving, Repairs & Installments, Export Center. Date filter, search, Preview, PDF, Excel, Print. |
| ✚ | **Sales History (Admin)** | **Every invoice and every sold item after the sale**, with IMEI and warranty-until date. Search by invoice, customer, phone number, product or **IMEI**. Reprint. |
| ✚ | **IMEI / Warranty Check** | Section 3. |
| ✚ | **Repairs & Service** | Phone repair job card: customer, **IMEI**, device, fault, condition, **accessories received**, technician, estimate, advance, expected date. Typing the IMEI shows if the phone was bought here and is **under warranty**, and fills the device. Pending → In Progress → Completed → Delivered (collect balance). Prints job ticket and receipt. |
| ✚ | **Installments** | POS payment **Installment**: down payment, months, interest %, first due date → monthly schedule. Collect payments (oldest first), overdue in red. |

Also: Purchase Returns, Expenses, Stock Search (brand / category / IMEI / low / out), Shop Settings, Database & Backup, and a **notifications bell** (out of stock, low stock, overdue installments, late repairs, phones ready to deliver).

**Cashier menu:** POS, Repairs, Installments, IMEI / Warranty Check, Stock Search, Customers. The Admin sees everything.

---

## 5. POS / Sales screen

| Button | Key |
|---|---|
| New Sale | F1 |
| Hold Bill / Recall Bill | F2 / F3 |
| Quantity Change (accessories) | F4 or double-click |
| Discount (item or bill, Rs. or %) | F5 |
| Go to search | F6 |
| Cash / Card / QR Pay | F7 / F8 / F10 |
| Change Price | F11 |
| Print / reprint invoice | F9 |
| **Complete Sale** | **F12** (or Enter in Paid Amount) |
| Remove Item / Cancel Sale | Del / Esc |

* Search by name, model, SKU, **IMEI**, or filter by **brand**. Scanning an IMEI or a barcode adds it directly.
* **You can't sell more than the stock** (or a phone that is not in stock). This is checked when adding and again inside the save transaction.
* Payment methods: Cash, Card, QR Pay, Bank Transfer, **Credit** (registered customer; over the credit limit needs an **Admin password**), **Installment**, **Split Payment**.
* **Change Price:** cashiers can sell between the wholesale and selling price; outside that needs an Admin password.
* Loyalty points: 1 point per Rs. 100 paid by a registered customer.

---

## 6. Reports

| Screen | Reports |
|---|---|
| Sales | Daily, Weekly, Monthly, Yearly, Date Range, Payment Method-wise, **IMEI Sales Register (phones sold)**, **Brand-wise**, Cashier-wise, Customer Credit Outstanding, Customer Report |
| Purchase | Daily, Monthly, Supplier-wise, Product-wise, Purchase Returns, GRN Details, Supplier Payables |
| Profit | Daily, Monthly, Product-wise, Category-wise, Gross Profit, Net Profit |
| Best Selling | Top 10 / 20 / 50 by Quantity, Revenue or Gross Profit |
| Stock & Slow Moving | Slow moving, Never sold, **IMEI Stock List (phones in stock, days in stock)**, Low Stock / Reorder |
| Repairs & Installments | Repair Jobs, Repair Income, Installment Contracts, Overdue Installments, Installment Collections |

Gross Profit = net sales − cost of goods sold (for phones, the purchase cost of that exact IMEI). Net Profit = Gross Profit + repair income − Expenses.

---

## 7. Backup and restore (important)

All data is in **one file**:

* **Automatic:** a backup every day when the app starts; the newest 30 are kept in `Documents\PhonePOS\Backups`.
* **Backup Now / Restore / Move the database:** Shop Settings → **Database & Backup** (Backup Now is also on the Login screen). Restore saves a safety copy first, then restarts.

> Copy the **Backups** folder to a pen drive or Google Drive every week.

---

## 8. Install on the shop PC

```bash
dotnet publish src/PhonePOS/PhonePOS.csproj -c Release -r win-x64 --self-contained true -o publish
```
Copy `publish` to the shop PC (for example `C:\PhonePOS`) and run `PhonePOS.exe`. No .NET and no database server needed.

> SQLite is for **one computer**. For several counters sharing data, move to a server database later.

---

## 9. Project structure

```
PhonePOS.sln
Database/
  01_Schema.sql            SQLite tables, views, default data (same script the app runs)
  02_SampleData.sql        optional demo data (phones with IMEIs)
src/PhonePOS/
  Program.cs               start-up: database → Login → Main window
  appsettings.json         shop details, database path, backup options
  Assets/                  logo.png (colour AB logo), receipt-logo.png (black & white, for receipts)
  Core/                    settings, branding (logo), session, password hashing, ID generator, validation
  Data/                    SQLite helper, shared queries incl. IMEI units (Repo.cs), dummy data generator (DemoData.cs)
  UI/                      theme, modern controls, charts, product picker, IMEI dialogs
  Forms/                   all screens (WarrantyCheckForm, ProductUnitsForm, …)
  Reports/                 report catalog (all report SQL), report screens, export
  Printing/                invoice / receipt, grid printer, PDF, Excel, Code 128 barcode
```

Key tables: `Products` (phone fields, `TrackImei`), `ProductUnits` (one row per IMEI: In Stock / Sold / Returned), `SaleItems` (`Imei`, `UnitId`, `WarrantyMonths`), `Repairs` (`Device`, `Imei`, `Accessories`). All SQL is parameterised and every stock / money change runs in one **transaction**.

---

## 10. Common problems

| Problem | Fix |
|---|---|
| "package Microsoft.Data.Sqlite not found" | Connect to the internet once → right-click the solution → **Restore NuGet Packages**. |
| "Could not open the database file" | **Database & Backup** → choose a folder you can write to (e.g. Documents). |
| A phone can't be sold | Its IMEI is not In Stock (already sold / returned). Check it in **IMEI / Warranty Check**. |
| Wrong IMEI typed at GRN | Products → **IMEI Units** → **Correct IMEI**. |
| Invoice too wide / small | Shop Settings → 58 mm or 80 mm, choose the receipt printer. |
