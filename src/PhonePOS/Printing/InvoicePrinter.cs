using System.Drawing.Printing;

namespace PhonePOS.Printing;

/// <summary>Sales invoice on a 58 mm / 80 mm thermal receipt printer (or any printer).</summary>
public static class InvoicePrinter
{
    public static void Print(string invoiceNo, bool preview) => ReceiptBuilder.Output(BuildDocument(invoiceNo), preview);

    /// <summary>Builds the receipt as a PrintDocument (used for printing and preview).</summary>
    public static PrintDocument BuildDocument(string invoiceNo)
    {
        var sale = Db.Row(@"SELECT s.*, c.CustomerName, c.PhoneNumber, c.OutstandingBalance, c.LoyaltyPoints, u.FullName AS Cashier
                            FROM Sales s JOIN Customers c ON c.CustomerId = s.CustomerId JOIN Users u ON u.UserId = s.UserId
                            WHERE s.InvoiceNumber = @i", ("@i", invoiceNo))
                   ?? throw new BusinessException($"Invoice {invoiceNo} was not found.");
        var items = Db.Query(@"SELECT p.ProductName, si.Imei, si.WarrantyMonths, si.Quantity, si.UnitPrice, si.DiscountAmount, si.LineTotal
                               FROM SaleItems si JOIN Products p ON p.ProductId = si.ProductId
                               WHERE si.InvoiceNumber = @i ORDER BY si.Id", ("@i", invoiceNo));
        var payments = Db.Query("SELECT Method, Amount, Reference FROM SalePayments WHERE InvoiceNumber = @i ORDER BY Id", ("@i", invoiceNo));
        var contract = Db.Row("SELECT * FROM InstallmentContracts WHERE InvoiceNumber = @i", ("@i", invoiceNo));

        var r = new ReceiptBuilder();
        r.ShopHeader(Conv.Str(sale["Status"]) == "Completed" ? "SALES INVOICE" : "INVOICE - " + Conv.Str(sale["Status"]).ToUpper());
        r.Row("Invoice: " + invoiceNo, Conv.Date(sale["SaleDate"])?.ToString("dd/MM/yyyy hh:mm tt"));
        r.Row("Cashier: " + Conv.Str(sale["Cashier"]), Conv.Str(sale["PriceType"]));
        bool registered = Conv.Str(sale["CustomerId"]) != Constants.WalkInCustomerId;
        if (registered) r.Row("Customer: " + Conv.Str(sale["CustomerName"]), Conv.Str(sale["PhoneNumber"]));
        if (Conv.Str(sale["Note"]).Length > 0) r.Row("Note: " + Conv.Str(sale["Note"]));
        var saleDate = Conv.Date(sale["SaleDate"]) ?? DateTime.Now;
        r.Sep().Row("Item", "Amount", r.Bold).Sep();
        int count = 0, qtyTotal = 0;
        foreach (DataRow it in items.Rows)
        {
            count++;
            var qty = Conv.Int(it["Quantity"]);
            qtyTotal += qty;
            r.Row($"{count}. {it["ProductName"]}", "", r.Bold);
            r.Row($"   {qty} x {Ui.Money(Conv.Dec(it["UnitPrice"]))}", Ui.Money(Conv.Dec(it["LineTotal"])));
            var disc = Conv.Dec(it["DiscountAmount"]);
            if (disc > 0) r.Row("   Discount", "-" + Ui.Money(disc));
            if (Conv.Str(it["Imei"]).Length > 0) r.Row("   IMEI: " + Conv.Str(it["Imei"]));
            var w = Conv.Int(it["WarrantyMonths"]);
            if (w > 0) r.Row($"   Warranty {w} month(s) - until {saleDate.AddMonths(w):dd/MM/yyyy}");
        }
        r.Sep();
        r.Row($"Items: {count}   Qty: {qtyTotal}");
        r.Row("Sub Total", Ui.Money(Conv.Dec(sale["SubTotal"])));
        if (Conv.Dec(sale["ItemDiscount"]) > 0) r.Row("Item Discount", "-" + Ui.Money(Conv.Dec(sale["ItemDiscount"])));
        if (Conv.Dec(sale["BillDiscount"]) > 0) r.Row("Bill Discount", "-" + Ui.Money(Conv.Dec(sale["BillDiscount"])));
        r.Row("NET TOTAL", "Rs. " + Ui.Money(Conv.Dec(sale["NetTotal"])), r.Big);
        r.Sep();
        foreach (DataRow p in payments.Rows)
        {
            var refText = Conv.Str(p["Reference"]);
            r.Row(Conv.Str(p["Method"]) + (refText.Length > 0 && refText != "Advance" ? $" ({refText})" : ""), Ui.Money(Conv.Dec(p["Amount"])));
        }
        r.Row("Tendered", Ui.Money(Conv.Dec(sale["TenderedAmount"])));
        if (Conv.Dec(sale["ChangeAmount"]) > 0) r.Row("Change", Ui.Money(Conv.Dec(sale["ChangeAmount"])), r.Bold);
        if (Conv.Dec(sale["CreditAmount"]) > 0)
        {
            r.Row("Credit (this bill)", Ui.Money(Conv.Dec(sale["CreditAmount"])), r.Bold);
            r.Row("Total outstanding", Ui.Money(Conv.Dec(sale["OutstandingBalance"])));
        }
        if (contract != null)
        {
            r.Sep().Center("INSTALLMENT PLAN " + Conv.Str(contract["ContractId"]), r.Bold);
            r.Row("Down payment", Ui.Money(Conv.Dec(contract["DownPayment"])));
            r.Row("Balance to pay", Ui.Money(Conv.Dec(contract["TotalPayable"])));
            r.Row($"{Conv.Int(contract["Months"])} monthly payments of", Ui.Money(Conv.Dec(contract["MonthlyAmount"])), r.Bold);
            var first = Db.Scalar("SELECT MIN(DueDate) FROM InstallmentSchedule WHERE ContractId = @c", ("@c", contract["ContractId"]));
            if (first != null) r.Row("First due date", Conv.Date(first)?.ToString("dd/MM/yyyy"));
        }
        if (registered && Conv.Int(sale["PointsEarned"]) > 0)
            r.Row($"Loyalty points earned: {Conv.Int(sale["PointsEarned"])}", $"Total: {Conv.Int(sale["LoyaltyPoints"])}");
        var savings = Conv.Dec(sale["ItemDiscount"]) + Conv.Dec(sale["BillDiscount"]);
        if (savings > 0) r.Sep().Center($"You saved Rs. {Ui.Money(savings)}", r.Bold);
        r.Sep();
        if (!string.IsNullOrWhiteSpace(AppConfig.Settings.ReceiptFooter)) r.Center(AppConfig.Settings.ReceiptFooter);
        r.Center("Warranty is valid only with this invoice and the IMEI.");
        r.Center("Physical / liquid damage is not covered by warranty.");
        if (AppConfig.Settings.ReceiptShowBarcode) r.BarcodeLine(invoiceNo);
        r.Center(" ");
        return r.Build("Invoice " + invoiceNo);
    }
}
