using System;

namespace AnyoneAuto.Selenium.Models
{
    internal sealed record MetaMaskConfig(
        string ExtensionLocation,
        bool IsPackedExtension,
        string ExtensionId,
        string UserDataDirectory,
        TimeSpan DefaultTimeout,
        string? ChromeBinaryLocation,
        string? MetaMaskProfile)
    {
        public Uri GetHomePageUri() => new($"chrome-extension://{ExtensionId}/home.html");

        public Uri GetPopupUri() => new($"chrome-extension://{ExtensionId}/popup.html");
    }
}
