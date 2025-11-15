namespace Tools.Accounts;

public enum AccountStatusEnum
{
    unknown,
    configured,
    locked,
    claimed,
    error_configured,
    error_locked,
    error_claimed,
    die
}
