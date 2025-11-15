namespace AnyoneAuto.Selenium.Configuration
{
    public sealed class MetaMaskOptions
    {
        public string? ExtensionLocation { get; set; }

        public string? ExtensionId { get; set; }

        public string? UserDataDirectory { get; set; }

        public string? BinaryLocation { get; set; }

        public int? DefaultTimeoutSeconds { get; set; }

        public bool AutoImportWallet { get; set; }

        public string? SecretRecoveryPhrase { get; set; }

        public string? WalletPassword { get; set; }
        public string? MetaMaskProfile { get; set; }

        public string[]? ActionSequence { get; set; }
    }
}