using OpenQA.Selenium;
using OpenQA.Selenium.Support.UI;

namespace AnyoneAuto.Selenium.Extensions
{
    internal static class WebDriverWaitExtensions
    {
        public static void ClickByXPath(this WebDriverWait wait, string xpath)
        {
            wait.Until(driver =>
            {
                var element = driver.FindElement(By.XPath(xpath));
                if (element.Displayed && element.Enabled)
                {
                    element.Click();
                    return true;
                }

                return false;
            });
        }

        public static void ClickByCss(this WebDriverWait wait, string selector)
        {
            wait.Until(driver =>
            {
                var element = driver.FindElement(By.CssSelector(selector));
                if (element.Displayed && element.Enabled)
                {
                    element.Click();
                    return true;
                }

                return false;
            });
        }
    }
}
