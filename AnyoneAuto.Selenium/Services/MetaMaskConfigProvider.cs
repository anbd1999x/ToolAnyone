using System;
using System.Collections.Generic;
using System.IO;
using AnyoneAuto.Selenium.Configuration;
using AnyoneAuto.Selenium.Models;
using Microsoft.Extensions.Options;

namespace AnyoneAuto.Selenium.Services
{
    internal interface IMetaMaskConfigProvider
    {
        MetaMaskConfig GetConfig();
    }

    internal sealed class MetaMaskConfigProvider : IMetaMaskConfigProvider
    {
        private readonly MetaMaskOptions _options;
        private MetaMaskConfig? _cachedConfig;
        private readonly object _sync = new();

        public MetaMaskConfigProvider(IOptions<MetaMaskOptions> options)
        {
            _options = options.Value;
        }

        public MetaMaskConfig GetConfig()
        {
            if (_cachedConfig != null)
            {
                return _cachedConfig;
            }

            lock (_sync)
            {
                _cachedConfig ??= BuildConfig();
                return _cachedConfig;
            }
        }

        private MetaMaskConfig BuildConfig()
        {
            var extensionPathRaw = _options.ExtensionLocation;
            if (string.IsNullOrWhiteSpace(extensionPathRaw))
            {
                throw new InvalidOperationException(
                    "Set MetaMask:ExtensionLocation in appsettings.json to the MetaMask CRX file or unpacked extension directory.");
            }

            var extensionPath = ResolveExtensionPath(extensionPathRaw, out var isFile, out var isDirectory);

            if (!isFile && !isDirectory)
            {
                throw new FileNotFoundException($"Could not find MetaMask extension at '{extensionPath}'.", extensionPath);
            }

            if (isFile)
            {
                ValidatePackedExtension(extensionPath);
            }

            var extensionId = string.IsNullOrWhiteSpace(_options.ExtensionId)
                ? "nkbihfbeogaeaoehlefnkodbefgpgknn"
                : _options.ExtensionId;

            var userDataDirRaw = _options.UserDataDirectory;
            if (string.IsNullOrWhiteSpace(userDataDirRaw))
            {
                userDataDirRaw = Path.Combine(AppContext.BaseDirectory, "chrome-user-data");
            }

            var userDataDirectory = Path.GetFullPath(Environment.ExpandEnvironmentVariables(userDataDirRaw));
            Directory.CreateDirectory(userDataDirectory);

            var chromeBinaryLocation = ResolveBinaryLocation(_options.BinaryLocation);

            var timeoutSeconds = _options.DefaultTimeoutSeconds.GetValueOrDefault(20);
            if (timeoutSeconds <= 0)
            {
                timeoutSeconds = 20;
            }

            return new MetaMaskConfig(
                extensionPath,
                IsPackedExtension: isFile,
                ExtensionId: extensionId!,
                UserDataDirectory: userDataDirectory,
                DefaultTimeout: TimeSpan.FromSeconds(timeoutSeconds),
                ChromeBinaryLocation: chromeBinaryLocation,
                MetaMaskProfile: _options.MetaMaskProfile);
        }

        private static void ValidatePackedExtension(string path)
        {
            using var stream = File.OpenRead(path);
            if (stream.Length < 4)
            {
                throw new InvalidOperationException($"MetaMask extension '{path}' is too small to be a valid CRX or ZIP package.");
            }

            Span<byte> header = stackalloc byte[4];
            if (stream.Read(header) < 4)
            {
                throw new InvalidOperationException($"MetaMask extension '{path}' is too small to be a valid CRX or ZIP package.");
            }

            var isCrx = header[0] == (byte)'C' && header[1] == (byte)'r' && header[2] == (byte)'2' && header[3] == (byte)'4';
            var isZip = header[0] == (byte)'P' && header[1] == (byte)'K';

            if (!isCrx && !isZip)
            {
                throw new InvalidOperationException($"MetaMask extension '{path}' is not a valid CRX/ZIP archive. Replace the placeholder with the actual MetaMask package or point to the unpacked extension directory.");
            }
        }

        private static string ResolveExtensionPath(string extensionPathRaw, out bool isFile, out bool isDirectory)
        {
            var expanded = Environment.ExpandEnvironmentVariables(extensionPathRaw).Trim();
            var candidates = new List<string>();

            if (!string.IsNullOrEmpty(expanded))
            {
                candidates.Add(Path.GetFullPath(expanded));

                if (!Path.IsPathRooted(expanded))
                {
                    var baseRelative = Path.Combine(AppContext.BaseDirectory, expanded);
                    candidates.Add(Path.GetFullPath(baseRelative));
                }
            }

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate))
                {
                    isFile = true;
                    isDirectory = false;
                    return candidate;
                }

                if (Directory.Exists(candidate))
                {
                    isFile = false;
                    isDirectory = true;
                    return candidate;
                }
            }

            isFile = false;
            isDirectory = false;
            return candidates.Count > 0 ? candidates[0] : expanded;
        }

        private static string? ResolveBinaryLocation(string? binaryLocationRaw)
        {
            if (string.IsNullOrWhiteSpace(binaryLocationRaw))
            {
                return null;
            }

            var expanded = Environment.ExpandEnvironmentVariables(binaryLocationRaw).Trim();
            var candidates = new List<string>();

            if (!string.IsNullOrEmpty(expanded))
            {
                candidates.Add(Path.GetFullPath(expanded));

                if (!Path.IsPathRooted(expanded))
                {
                    var baseRelative = Path.Combine(AppContext.BaseDirectory, expanded);
                    candidates.Add(Path.GetFullPath(baseRelative));
                }
            }

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            var firstCandidate = candidates.Count > 0 ? candidates[0] : expanded;
            throw new FileNotFoundException($"Could not find Chromium/Chrome binary at '{firstCandidate}'.", firstCandidate);
        }
    }
}
