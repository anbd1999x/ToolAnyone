namespace Tools.Accounts;

public sealed record AccountCredential(
    AccountStatusEnum Status,
    string Nickname,
    string Host,
    string? Username,
    string? Password,
    string? Fingerprint,
    string? Folder,
    int RowIndex);
