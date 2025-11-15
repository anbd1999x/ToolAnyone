using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using OpenQA.Selenium;
using OpenQA.Selenium.Support.UI;
using SeleniumExtras.WaitHelpers;

namespace AnyoneAuto.Selenium.Services
{
    internal sealed record RunningNode(string Id, string Name, IWebElement Row);

    internal sealed record NodeScrapeResult(
        IReadOnlyList<RunningNode> RunningNodes,
        IReadOnlyList<RunningNode> ClaimableNodes,
        IReadOnlyList<RunningNode> LockableNodes);

    internal static class NodeScraper
    {
        private static readonly By TableBodyLocator = By.CssSelector("tbody");
        private static readonly By TableRowLocator = By.CssSelector("tbody tr");
        private static readonly By FingerprintLocator = By.CssSelector("td:first-child > span");
        internal static readonly By ClaimNowButtonLocator = By.XPath(".//button[normalize-space()='Claim Now' and not(@disabled)]");
        internal static readonly By LockButtonLocator = By.XPath(".//button[.//div[normalize-space()='Lock'] and not(@disabled)]");

        public static NodeScrapeResult Scrape(IWebDriver driver, TimeSpan? waitTimeout = null)
        {
            if (driver == null)
            {
                throw new ArgumentNullException(nameof(driver));
            }

            var wait = new WebDriverWait(driver, waitTimeout ?? TimeSpan.FromSeconds(10));
            wait.IgnoreExceptionTypes(typeof(NoSuchElementException), typeof(StaleElementReferenceException));
            wait.Until(ExpectedConditions.ElementExists(TableBodyLocator));

            var runningNodes = new List<RunningNode>();
            var claimableNodes = new List<RunningNode>();
            var lockableNodes = new List<RunningNode>();

            foreach (var row in driver.FindElements(TableRowLocator))
            {
                try
                {
                    var fingerprint = GetTextOrEmpty(row, FingerprintLocator);
                    if (string.IsNullOrWhiteSpace(fingerprint))
                    {
                        continue;
                    }

                    var nickname = GetCellText(row, 2);
                    var node = new RunningNode(fingerprint, nickname, row);
                    runningNodes.Add(node);

                    if (HasClickable(row, ClaimNowButtonLocator))
                    {
                        claimableNodes.Add(node);
                    }

                    if (HasClickable(row, LockButtonLocator))
                    {
                        lockableNodes.Add(node);
                    }
                }
                catch (StaleElementReferenceException)
                {
                    // Row detached while scanning; skip.
                }
            }

            return new NodeScrapeResult(
                new ReadOnlyCollection<RunningNode>(runningNodes),
                new ReadOnlyCollection<RunningNode>(claimableNodes),
                new ReadOnlyCollection<RunningNode>(lockableNodes));
        }

        public static RunningNode? FindNodeByFingerprint(IWebDriver driver, string fingerprint, TimeSpan? waitTimeout = null)
        {
            if (driver == null)
            {
                throw new ArgumentNullException(nameof(driver));
            }

            if (string.IsNullOrWhiteSpace(fingerprint))
            {
                throw new ArgumentException("Fingerprint must be provided.", nameof(fingerprint));
            }

            var wait = new WebDriverWait(driver, waitTimeout ?? TimeSpan.FromSeconds(10));
            wait.IgnoreExceptionTypes(typeof(NoSuchElementException), typeof(StaleElementReferenceException));

            var bodyVisible = ExpectedConditions.ElementIsVisible(TableBodyLocator);
            var rowVisible = ExpectedConditions.ElementIsVisible(TableRowLocator);

            wait.Until(d => bodyVisible(d) != null && rowVisible(d) != null);

            var normalizedFingerprint = fingerprint.Trim();

            foreach (var row in driver.FindElements(TableRowLocator))
            {
                try
                {
                    var rowFingerprint = GetTextOrEmpty(row, FingerprintLocator);
                    if (!string.IsNullOrWhiteSpace(rowFingerprint) &&
                        string.Equals(rowFingerprint.Trim(), normalizedFingerprint, StringComparison.OrdinalIgnoreCase))
                    {
                        var nickname = GetCellText(row, 2);
                        return new RunningNode(rowFingerprint, nickname, row);
                    }
                }
                catch (StaleElementReferenceException)
                {
                    // Row detached while scanning; try the next one.
                }
            }

            return null;
        }

        private static bool HasClickable(ISearchContext scope, By locator)
        {
            try
            {
                var element = scope.FindElement(locator);
                return element.Displayed && element.Enabled;
            }
            catch
            {
                return false;
            }
        }

        private static string GetTextOrEmpty(ISearchContext scope, By locator)
        {
            try
            {
                return scope.FindElement(locator).Text.Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string GetCellText(IWebElement row, int indexOneBased)
        {
            try
            {
                var cells = row.FindElements(By.CssSelector("td"));
                if (cells.Count >= indexOneBased)
                {
                    return cells[indexOneBased - 1].Text.Trim();
                }
            }
            catch
            {
                // ignore lookup issues
            }

            return string.Empty;
        }
    }
}
