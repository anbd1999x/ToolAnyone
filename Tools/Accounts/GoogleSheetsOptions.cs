namespace Tools.Accounts;

public sealed class GoogleSheetsOptions
{
    public bool Enabled { get; set; }
    public string? SpreadsheetId { get; set; }
    public string? Range { get; set; }
    public string? CredentialsPath { get; set; }
    public string? AccountWorksheetName { get; set; }
    public bool UseServiceAccount { get; set; } = true;
    public string? ApplicationName { get; set; }
}
