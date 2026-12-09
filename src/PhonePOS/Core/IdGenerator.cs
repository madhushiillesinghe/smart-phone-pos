namespace PhonePOS.Core;

/// <summary>Generates sequential codes such as U0001, P00001, GRN-000001, INV-000001.</summary>
public static class IdGenerator
{
    public static string Next(string table, string column, string prefix, int digits, DbTx tx = null)
    {
        // table / column names are fixed constants from code (never user input)
        var start = prefix.Length + 1;
        var sql = $"SELECT IFNULL(MAX(CAST(substr({column}, {start}) AS INTEGER)), 0) + 1 " +
                  $"FROM {table} WHERE {column} LIKE @p AND substr({column}, {start}) GLOB '[0-9]*'";
        var value = tx != null ? tx.Scalar(sql, ("@p", prefix + "%")) : Db.Scalar(sql, ("@p", prefix + "%"));
        var n = Convert.ToInt32(value);
        return prefix + n.ToString(new string('0', digits));
    }

    public static string User(DbTx tx = null) => Next("Users", "UserId", "U", 4, tx);
    public static string Product(DbTx tx = null) => Next("Products", "ProductId", "P", 5, tx);
    public static string Sku(DbTx tx = null) => Next("Products", "SKU", "PH-", 5, tx);
    public static string Supplier(DbTx tx = null) => Next("Suppliers", "SupplierId", "S", 4, tx);
    public static string Customer(DbTx tx = null) => Next("Customers", "CustomerId", "C", 4, tx);
    public static string Grn(DbTx tx = null) => Next("GRN", "GRNNumber", "GRN-", 6, tx);
    public static string PurchaseReturn(DbTx tx = null) => Next("PurchaseReturns", "ReturnNumber", "PR-", 6, tx);
    public static string Invoice(DbTx tx = null) => Next("Sales", "InvoiceNumber", "INV-", 6, tx);
    public static string Repair(DbTx tx = null) => Next("Repairs", "RepairId", "REP-", 6, tx);
    public static string Contract(DbTx tx = null) => Next("InstallmentContracts", "ContractId", "INS-", 6, tx);
}
