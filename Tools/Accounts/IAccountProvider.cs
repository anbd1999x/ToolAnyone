using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Tools.Accounts;

public interface IAccountProvider
{
    bool IsConfigured { get; }
    Task<IReadOnlyList<AccountCredential>> GetAccountsAsync(CancellationToken cancellationToken);
    Task UpdateAccountAsync(AccountCredential account, AccountStatusEnum status, string? fingerprint, string? downloadFolderPath, CancellationToken cancellationToken);
    Task UpdateAccountStatusAsync(AccountCredential account, AccountStatusEnum status, CancellationToken cancellationToken);
}
