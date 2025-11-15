using AnyoneAuto.Selenium.Configuration;
using AnyoneAuto.Selenium.Models;
using Microsoft.Extensions.Options;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Support.UI;
using SeleniumExtras.WaitHelpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace AnyoneAuto.Selenium.Services
{
    internal sealed class MetaMaskAutomation
    {
        private readonly MetaMaskConfig _config;
        private readonly MetaMaskOptions _options;

        public MetaMaskAutomation(IMetaMaskConfigProvider configProvider, IOptions<MetaMaskOptions> options)
        {
            _config = configProvider.GetConfig();
            _options = options.Value;
        }

        public ChromeDriver StartChrome()
        {
            var options = new ChromeOptions();
            options.AddArgument("--disable-gpu");
            options.AddArgument("--start-maximized");
            options.AddArgument("--no-first-run");
            options.AddArgument("--disable-blink-features=AutomationControlled");
            options.AddExcludedArgument("enable-automation");
            options.AddAdditionalOption("useAutomationExtension", false);

            // Sử dụng profile riêng biệt
            options.AddArgument($"--user-data-dir={_config.MetaMaskProfile}");

            if (!string.IsNullOrWhiteSpace(_config.ChromeBinaryLocation))
            {
                options.BinaryLocation = _config.ChromeBinaryLocation;
            }

            if (_config.IsPackedExtension)
            {
                options.AddExtension(_config.ExtensionLocation);
            }
            else
            {
                options.AddArgument($"--load-extension={_config.ExtensionLocation}");
            }

            var service = ChromeDriverService.CreateDefaultService();
            service.SuppressInitialDiagnosticInformation = true;
            service.HideCommandPromptWindow = true;

            return new ChromeDriver(service, options);
        }

        public void OpenMetaMaskPopup(IWebDriver driver)
        {
            driver.SwitchTo().NewWindow(WindowType.Tab);
            driver.Navigate().GoToUrl(_config.GetPopupUri());
        }

        public void OpenMetaMaskHome(IWebDriver driver)
        {
            driver.SwitchTo().NewWindow(WindowType.Tab);
            driver.Navigate().GoToUrl(_config.GetHomePageUri());
        }
        public void OpenDashboard(IWebDriver driver, string? fingerprint = null, bool openInNewTab = true)
        {
            if (openInNewTab)
            {
                driver.SwitchTo().NewWindow(WindowType.Tab);
            }

            var targetUrl = string.IsNullOrWhiteSpace(fingerprint)
                ? "https://dashboard.anyone.io/#/relays"
                : $"https://dashboard.anyone.io/#/relays/{Uri.EscapeDataString(fingerprint)}";

            driver.Navigate().GoToUrl(targetUrl);
        }

        public void ImportWalletFromConfig(IWebDriver driver)
        {
            if (driver == null)
            {
                throw new ArgumentNullException(nameof(driver));
            }

            if (string.IsNullOrWhiteSpace(_options.SecretRecoveryPhrase) ||
                string.IsNullOrWhiteSpace(_options.WalletPassword))
            {
                throw new InvalidOperationException(
                    "Configure MetaMask:SecretRecoveryPhrase and MetaMask:WalletPassword before importing a wallet.");
            }

            OpenMetaMaskHome(driver);

            ClickByCss(driver, "[data-testid='onboarding-import-wallet']");
            ClickByXPath(driver, "/html/body/div[3]/div[3]/div/section/div/button[3]");
            ClickByXPath(driver, "//button[text()='No Thanks']");

            var inputFields = FindElementsWithRetry(driver, By.XPath("//input"), 3);
            if (inputFields.Count < 3)
            {
                Console.WriteLine("[WARN] Could not find the expected MetaMask import input fields.");
                return;
            }

            var seed = _options.SecretRecoveryPhrase.Trim();
            TrySetText(inputFields[0], seed);

            var password = _options.WalletPassword.Trim();
            TrySetText(inputFields[1], password);
            TrySetText(inputFields[2], password);

            ClickByCss(driver, ".first-time-flow__terms");
            ClickByXPath(driver, "//button[text()='Import']");
            ClickByXPath(driver, "//button[text()='All Done']");
        }

        public void LoginToMetaMask(IWebDriver driver)
        {
            if (driver == null)
            {
                throw new ArgumentNullException(nameof(driver));
            }

            var configuredPassword = _options.WalletPassword;
            if (string.IsNullOrWhiteSpace(configuredPassword))
            {
                throw new InvalidOperationException("Set MetaMask:WalletPassword in appsettings.json before trying to log in.");
            }

            var password = configuredPassword.Trim();
            if (password.Length == 0)
            {
                throw new InvalidOperationException("MetaMask:WalletPassword cannot be empty after trimming.");
            }

            var passwordBox = FindElementWithRetry(driver, By.Id("password"));
            if (passwordBox == null)
            {
                Console.WriteLine("Password field was not found. MetaMask may already be unlocked.");
                return;
            }

            FillField(driver, "#password", password);
            SubmitForm(driver, "[data-testid='unlock-submit']");
        }

        public void ConfirmApproval(IWebDriver driver)
        {
            ExecutePopupAction(driver, "//button[text()='Confirm']", "Approval transaction confirmed.");
        }

        public void RejectApproval(IWebDriver driver)
        {
            ExecutePopupAction(
                driver,
                "//*[@id='app-content']/div/div[3]/div/div[4]/footer/button[1]",
                "Approval transaction rejected.");
        }
        public bool ResolveLockNode(IWebDriver driver, string fingerprint)
        {
            if (driver == null)
            {
                throw new ArgumentNullException(nameof(driver));
            }
            var node = NodeScraper.FindNodeByFingerprint(driver, fingerprint);
            if (node is null)
            {
                Console.WriteLine($"No nodes found for fingerprint '{fingerprint}'.");
                return false;
            }
            try
            {
                var wait = new WebDriverWait(driver, TimeSpan.FromSeconds(15));
                var lockButton = wait.Until(_ =>
                {
                    try
                    {
                        var el = node.Row.FindElement(NodeScraper.LockButtonLocator);
                        return (el.Displayed && el.Enabled) ? el : null;
                    }
                    catch { return null; }
                });
                ScrollIntoView(driver, lockButton);
                lockButton.Click();
                Thread.Sleep(TimeSpan.FromSeconds(60));
                ConfirmApproval(driver);
                Thread.Sleep(TimeSpan.FromSeconds(60));
                ConfirmApproval(driver);
                Thread.Sleep(TimeSpan.FromSeconds(60));
                Console.WriteLine($"Triggered lock for node {DescribeNode(node)}.");
                return true;
            }
            catch (StaleElementReferenceException)
            {
                Console.WriteLine($"[WARN] Node {node.Id} changed before lock action could complete.");
            }
            catch (NoSuchElementException)
            {
                Console.WriteLine($"[WARN] Lock button missing for node {node.Id}.");
            }
            catch (ElementClickInterceptedException ex)
            {
                Console.WriteLine($"[WARN] Failed to click lock for node {node.Id}: {ex.Message}");
            }
            catch(Exception ex)
            {
                Console.WriteLine($"[WARN] Failed to click lock for node {node.Id}: {ex.Message}");
            }
            return false;
        }

        public bool ResolveClaimNode(IWebDriver driver, string fingerprint)
        {
            if (driver == null)
            {
                throw new ArgumentNullException(nameof(driver));
            }
            var node = NodeScraper.FindNodeByFingerprint(driver, fingerprint);
            if (node is null)
            {
                Console.WriteLine($"No nodes found for fingerprint '{fingerprint}'.");
                return false;
            }
            try
            {
                var wait = new WebDriverWait(driver, TimeSpan.FromSeconds(15));
                var lockButton = wait.Until(_ =>
                {
                    try
                    {
                        var el = node.Row.FindElement(NodeScraper.ClaimNowButtonLocator);
                        return (el.Displayed && el.Enabled) ? el : null;
                    }
                    catch { return null; }
                });
                ScrollIntoView(driver, lockButton);
                lockButton.Click();
                Thread.Sleep(TimeSpan.FromSeconds(60));
                ConfirmApproval(driver);
                Thread.Sleep(TimeSpan.FromSeconds(60));
                ConfirmApproval(driver);
                Thread.Sleep(TimeSpan.FromSeconds(60));
                Console.WriteLine($"Triggered lock for node {DescribeNode(node)}.");
                return true;
            }
            catch (StaleElementReferenceException)
            {
                Console.WriteLine($"[WARN] Node {node.Id} changed before lock action could complete.");
            }
            catch (NoSuchElementException)
            {
                Console.WriteLine($"[WARN] Lock button missing for node {node.Id}.");
            }
            catch (ElementClickInterceptedException ex)
            {
                Console.WriteLine($"[WARN] Failed to click lock for node {node.Id}: {ex.Message}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[WARN] Failed to click lock for node {node.Id}: {ex.Message}");
            }
            return false;
        }
        private static void ClickByCss(IWebDriver driver, string selector)
        {
            ClickElement(driver, By.CssSelector(selector), $"CSS selector '{selector}'");
        }

        private static void ClickByXPath(IWebDriver driver, string xpath)
        {
            ClickElement(driver, By.XPath(xpath), $"XPath '{xpath}'");
        }

        private static void ClickElement(IWebDriver driver, By locator, string description)
        {
            var element = FindElementWithRetry(driver, locator);
            if (element == null)
            {
                Console.WriteLine($"[WARN] Could not find element for {description}.");
                return;
            }

            ScrollIntoView(driver, element);
            if (!element.Enabled)
            {
                Console.WriteLine($"[WARN] Element for {description} is disabled.");
                return;
            }

            element.Click();
        }

        private static void FillField(IWebDriver driver, string? selector, string value)
        {
            if (string.IsNullOrWhiteSpace(selector) || string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            try
            {
                var element = FindElementWithRetry(driver, By.CssSelector(selector));
                if (element == null)
                {
                    Console.WriteLine($"[WARN] Could not find element for selector '{selector}'.");
                    return;
                }

                ScrollIntoView(driver, element);

                if (!element.Enabled)
                {
                    return;
                }

                switch (element.TagName.ToLowerInvariant())
                {
                    case "select":
                        var select = new SelectElement(element);
                        TrySelect(select, value);
                        break;
                    case "input":
                        HandleInputElement(element, value);
                        break;
                    default:
                        TrySetText(element, value);
                        break;
                }
            }
            catch (NoSuchElementException)
            {
                Console.WriteLine($"[WARN] Could not find element for selector '{selector}'.");
            }
        }

        private static void TrySelect(SelectElement select, string value)
        {
            try
            {
                select.SelectByText(value);
            }
            catch (NoSuchElementException)
            {
                try
                {
                    select.SelectByValue(value);
                }
                catch (NoSuchElementException)
                {
                    if (select.Options.Count > 0)
                    {
                        select.SelectByIndex(0);
                    }
                }
            }
        }

        private static void HandleInputElement(IWebElement element, string value)
        {
            var inputType = element.GetAttribute("type")?.ToLowerInvariant();
            if (inputType is "checkbox" or "radio")
            {
                var shouldSelect = value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                                   value.Equals("1", StringComparison.OrdinalIgnoreCase);
                if (element.Selected != shouldSelect)
                {
                    element.Click();
                }

                return;
            }

            TrySetText(element, value);
        }

        private static void TrySetText(IWebElement element, string value)
        {
            try
            {
                element.Clear();
            }
            catch
            {
                // Ignored: some inputs may not support Clear()
            }

            element.SendKeys(value);
        }

        private static void SubmitForm(IWebDriver driver, string? selector)
        {
            if (string.IsNullOrWhiteSpace(selector))
            {
                return;
            }

            var submitElement = FindElementWithRetry(driver, By.CssSelector(selector));
            if (submitElement == null)
            {
                Console.WriteLine($"[WARN] Could not find submit element for selector '{selector}'.");
                return;
            }

            ScrollIntoView(driver, submitElement);
            if (!submitElement.Enabled)
            {
                return;
            }

            submitElement.Click();
        }

        private static string DescribeNode(RunningNode node)
        {
            return string.IsNullOrWhiteSpace(node.Name) ? node.Id : $"{node.Name} ({node.Id})";
        }

        private void ExecutePopupAction(IWebDriver driver, string buttonXPath, string successMessage)
        {
            if (driver == null)
            {
                throw new ArgumentNullException(nameof(driver));
            }

            var originalHandle = driver.CurrentWindowHandle;
            driver.SwitchTo().NewWindow(WindowType.Tab);
            var popupHandle = driver.CurrentWindowHandle;

            try
            {
                driver.Navigate().GoToUrl(_config.GetPopupUri());
                var wait = new WebDriverWait(driver, TimeSpan.FromSeconds(20));
                var button = wait.Until(_ =>
                {
                    try
                    {
                        var el = driver.FindElement(By.XPath(buttonXPath));
                        return (el.Displayed && el.Enabled) ? el : null;
                    }
                    catch { return null; }
                });
                if (button == null)
                {
                    throw new Exception($"[WARN] Could not locate button using XPath '{buttonXPath}'.");
                }

                ScrollIntoView(driver, button);
                if (!button.Enabled)
                {
                    throw new Exception($"[WARN] Target button is disabled.");
                }

                button.Click();
                Console.WriteLine(successMessage);
            }
            finally
            {
                try
                {
                    if (driver.WindowHandles.Contains(popupHandle))
                    {
                        driver.Close();
                    }
                }
                catch (WebDriverException)
                {
                    // Ignore close errors
                }

                try
                {
                    if (driver.WindowHandles.Contains(originalHandle))
                    {
                        driver.SwitchTo().Window(originalHandle);
                    }
                    else if (driver.WindowHandles.Count > 0)
                    {
                        driver.SwitchTo().Window(driver.WindowHandles[0]);
                    }
                }
                catch (WebDriverException)
                {
                    // Ignore switch errors
                }
            }
        }

        private static IWebElement? FindElementWithRetry(IWebDriver driver, By locator, int attempts = 10, int delayMilliseconds = 500)
        {
            for (var attempt = 0; attempt < attempts; attempt++)
            {
                var elements = driver.FindElements(locator);
                if (elements.Count > 0)
                {
                    return elements[0];
                }

                Thread.Sleep(delayMilliseconds);
            }

            return null;
        }

        private static IReadOnlyList<IWebElement> FindElementsWithRetry(IWebDriver driver, By locator, int minimumCount, int attempts = 10, int delayMilliseconds = 500)
        {
            for (var attempt = 0; attempt < attempts; attempt++)
            {
                var elements = driver.FindElements(locator);
                if (elements.Count >= minimumCount)
                {
                    return elements;
                }

                Thread.Sleep(delayMilliseconds);
            }

            return Array.Empty<IWebElement>();
        }

        private static void ScrollIntoView(IWebDriver driver, IWebElement element)
        {
            if (driver is IJavaScriptExecutor js)
            {
                js.ExecuteScript("arguments[0].scrollIntoView({block: 'center', inline: 'nearest'});", element);
            }
        }
    }
}
