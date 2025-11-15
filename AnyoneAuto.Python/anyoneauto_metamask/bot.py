from __future__ import annotations

import time
from dataclasses import dataclass
from pathlib import Path
from typing import Optional

from selenium import webdriver
from selenium.common.exceptions import NoSuchElementException, WebDriverException
from selenium.webdriver.chrome.options import Options as ChromeOptions
from selenium.webdriver.chrome.service import Service as ChromeService
from selenium.webdriver.common.by import By
from selenium.webdriver.remote.webdriver import WebDriver
from selenium.webdriver.remote.webelement import WebElement

PROJECT_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_EXTENSION_PATH = (PROJECT_ROOT / "crx" / "origin.crx").resolve()
DEFAULT_EXTENSION_ID = "nkbihfbeogaeaoehlefnkodbefgpgknn"
DEFAULT_USER_DATA_DIR = (PROJECT_ROOT / "chrome-user-data").resolve()
DEFAULT_CHROME_BINARY = Path(r"D:\\download\\chrome-win64\\chrome-win64\\chrome.exe").resolve()


def _resolve_path(path: Path) -> Path:
    try:
        return path.expanduser().resolve()
    except (FileNotFoundError, RuntimeError):
        return path.expanduser().absolute()


@dataclass
class MetaMaskBotConfig:
    extension_path: Path = DEFAULT_EXTENSION_PATH
    extension_id: str = DEFAULT_EXTENSION_ID
    user_data_dir: Path = DEFAULT_USER_DATA_DIR
    chrome_binary_path: Path = DEFAULT_CHROME_BINARY


class MetaMaskBot:
    """Utility wrapper that mirrors the behaviour of the reference selenium script."""

    def __init__(self, config: Optional[MetaMaskBotConfig] = None) -> None:
        config = config or MetaMaskBotConfig()

        extension_path = _resolve_path(config.extension_path)
        user_data_dir = _resolve_path(config.user_data_dir)
        chrome_binary_path = _resolve_path(config.chrome_binary_path)
        if not chrome_binary_path.exists():
            raise FileNotFoundError(
                f"Chrome binary not found at '{chrome_binary_path}'. Update DEFAULT_CHROME_BINARY or pass chromeBinary."
            )

        self._config = MetaMaskBotConfig(
            extension_path=extension_path,
            extension_id=config.extension_id,
            user_data_dir=user_data_dir,
            chrome_binary_path=chrome_binary_path,
        )
        self._driver: Optional[WebDriver] = None

    # -- public API -----------------------------------------------------
    @property
    def driver(self) -> WebDriver:
        if self._driver is None:
            raise RuntimeError("Selenium WebDriver is not initialized. Call launch_webdriver first.")
        return self._driver

    def launch_webdriver(self) -> WebDriver:
        extension_path = self._config.extension_path
        if not extension_path.exists():
            raise FileNotFoundError(
                f"MetaMask extension not found at '{extension_path}'. "
                "Place origin.crx under AnyoneAuto.Python/crx or pass a custom path."
            )

        user_data_dir = self._config.user_data_dir
        user_data_dir.mkdir(parents=True, exist_ok=True)

        chrome_options = ChromeOptions()
        chrome_options.add_argument(f"--user-data-dir={user_data_dir}")
        chrome_options.binary_location = str(self._config.chrome_binary_path)

        suffix = extension_path.suffix.lower()
        if suffix in {".crx", ".zip"}:
            chrome_options.add_extension(str(extension_path))
        else:
            chrome_options.add_argument(f"--load-extension={extension_path}")

        service = ChromeService()

        try:
            self._driver = webdriver.Chrome(service=service, options=chrome_options)
        except WebDriverException as exc:
            raise RuntimeError(
                f"Failed to launch Chrome with extension '{extension_path}': {exc.msg}"
            ) from exc

        time.sleep(5)
        print("Extension has been loaded")
        return self._driver

    def metamask_setup(self, recovery_phrase: str, password: str) -> None:
        driver = self.driver
        self._open_extension_home();

        self._click(By.XPATH, "//button[text()='I have an existing wallet']")
        self._click(By.XPATH, "//button[text()='Import using Secret Recovery Phrase']")

        time.sleep(5)
        textarea = driver.find_element(By.XPATH, "//textarea")
        textarea.send_keys(recovery_phrase);
        self._click(By.XPATH, "//button[text()='Continue']")

        inputs = driver.find_elements(By.XPATH, "//input")
        inputs[0].send_keys(password)
        inputs[1].send_keys(password);
        inputs[2].click();
        self._click(By.XPATH, "//button[text()='Create password']")
        self._click(By.XPATH, "//button[text()='No thanks']")
        self._click(By.XPATH, "//button[text()='Done']")
        self._click(By.XPATH, "//button[text()='Continue']")
        self._click(By.XPATH, "//button[text()='Done']")

        print("Wallet has been imported successfully")
        time.sleep(3)

    def change_network(self, network_name: str) -> None:
        self._open_extension_home()
        print("Changing network")
        time.sleep(5)

        self._click(By.XPATH, "//*[@id='app-content']/div/div[1]/div/div[2]/div[1]/div/span")
        time.sleep(2)
        container = self._find(By.XPATH, "//*[@id='app-content']/div/div[3]/div")
        time.sleep(2)
        items = container.find_elements(By.TAG_NAME, "li")
        for item in items:
            if item.text.strip() == network_name:
                item.click()
                print(f"{network_name} is selected")
                time.sleep(2)
                self._focus_window(0)
                time.sleep(3)
                return
        print("Please provide a valid network name")
        self._focus_window(0)
        time.sleep(3)

    def connect_site(self) -> None:
        driver = self.driver
        time.sleep(3)
        driver.switch_to.new_window("tab")
        driver.get(self._popup_url())
        time.sleep(5)
        self._scroll_to_bottom()
        time.sleep(3)
        self._click(By.XPATH, "//*[@id='app-content']/div/div[3]/div/div[2]/div[4]/div[2]/button[2]")
        time.sleep(1)
        self._click(By.XPATH, "//*[@id='app-content']/div/div[3]/div/div[2]/div[2]/div[2]/footer/button[2]")
        time.sleep(3)
        print("Site connected to MetaMask")
        self._focus_window(0)
        time.sleep(3)

    def confirm_approval(self) -> None:
        self._popup_action(
            "//button[text()='Confirm']",
            "Approval transaction confirmed",
        )

    def reject_approval(self) -> None:
        self._popup_action(
            "//*[@id='app-content']/div/div[3]/div/div[4]/footer/button[1]",
            "Approval transaction rejected",
        )

    def confirm_transaction(self) -> None:
        self._popup_action(
            "//*[@id='app-content']/div/div[3]/div/div[3]/div[3]/footer/button[2]",
            "Transaction confirmed",
        )

    def reject_transaction(self) -> None:
        self._popup_action(
            "//*[@id='app-content']/div/div[3]/div/div[3]/div[3]/footer/button[1]",
            "Transaction rejected",
        )

    def add_token(self, token_address: str) -> None:
        self._open_extension_home()
        print("Adding token")
        time.sleep(5)
        self._click(By.XPATH, "//*[@id='app-content']/div/div[4]/div/div/div/div[3]/div/div[3]/button")
        time.sleep(2)
        field = self._find(By.ID, "custom-address")
        field.clear()
        field.send_keys(token_address)
        time.sleep(5)
        self._click(By.XPATH, "//*[@id='app-content']/div/div[4]/div/div[2]/div[2]/footer/button[2]")
        time.sleep(2)
        self._click(By.XPATH, "//*[@id='app-content']/div/div[4]/div/div[3]/footer/button[2]")
        self._focus_window(0)
        time.sleep(3)

    def sign_confirm(self) -> None:
        self._popup_action(
            "//*[@id='app-content']/div/div[3]/div/div[3]/button[2]",
            "Signature confirmed",
        )

    def sign_reject(self) -> None:
        self._popup_action(
            "//*[@id='app-content']/div/div[3]/div/div[3]/button[1]",
            "Signature rejected",
        )

    # -- helpers --------------------------------------------------------
    def _popup_action(self, button_xpath: str, message: str) -> None:
        driver = self.driver
        driver.switch_to.new_window("tab")
        driver.get(self._popup_url())
        time.sleep(5)
        self._click(By.XPATH, button_xpath)
        print(message)
        self._focus_window(0)
        time.sleep(3)

    def _open_extension_home(self) -> None:
        driver = self.driver
        driver.switch_to.new_window("tab")
        driver.get(self._home_url())


    def _scroll_to_bottom(self) -> None:
        driver = self.driver
        driver.execute_script("window.scrollBy(0, document.body.scrollHeight)")

    def _home_url(self) -> str:
        return f"chrome-extension://{self._config.extension_id}/home.html"

    def _popup_url(self) -> str:
        return f"chrome-extension://{self._config.extension_id}/popup.html"

    def _focus_window(self, index: int) -> None:
        driver = self.driver
        handles = driver.window_handles
        if index >= len(handles):
            raise RuntimeError(f"No window handle at index {index}. Current handles: {handles}")
        driver.switch_to.window(handles[index])

    def _click(self, by: str, selector: str) -> None:
        element = self._find(by, selector)
        element.click()

    def _find(self, by: str, selector: str) -> WebElement:
        driver = self.driver
        try:
            return driver.find_element(by, selector)
        except NoSuchElementException as exc:
            raise RuntimeError(f"Element not found using {by}='{selector}'") from exc


# -- module level compatibility helpers -------------------------------

_current_bot: Optional[MetaMaskBot] = None


def _get_or_create_bot(config: Optional[MetaMaskBotConfig] = None) -> MetaMaskBot:
    global _current_bot
    if config is not None:
        _current_bot = MetaMaskBot(config)
    if _current_bot is None:
        _current_bot = MetaMaskBot()
    return _current_bot


def _ensure_bot() -> MetaMaskBot:
    if _current_bot is None:
        raise RuntimeError("MetaMask bot not initialized. Call launchSeleniumWebdriver first.")
    return _current_bot


def launchSeleniumWebdriver(
    *,
    extensionPath: Optional[str] = None,
    userDataDir: Optional[str] = None,
    chromeBinary: Optional[str] = None,
) -> WebDriver:
    extension_override = Path(extensionPath).expanduser() if extensionPath else DEFAULT_EXTENSION_PATH
    user_data_override = Path(userDataDir).expanduser() if userDataDir else DEFAULT_USER_DATA_DIR
    chrome_binary_override = Path(chromeBinary).expanduser() if chromeBinary else DEFAULT_CHROME_BINARY

    config = MetaMaskBotConfig(
        extension_path=extension_override,
        extension_id=DEFAULT_EXTENSION_ID,
        user_data_dir=user_data_override,
        chrome_binary_path=chrome_binary_override,
    )

    bot = _get_or_create_bot(config)
    return bot.launch_webdriver()


def metamaskSetup(recoveryPhrase: str, password: str) -> None:
    bot = _ensure_bot()
    bot.metamask_setup(recovery_phrase=recoveryPhrase, password=password)


def changeMetamaskNetwork(networkName: str) -> None:
    bot = _ensure_bot()
    bot.change_network(network_name=networkName)


def connectToWebsite() -> None:
    bot = _ensure_bot()
    bot.connect_site()


def confirmApprovalFromMetamask() -> None:
    bot = _ensure_bot()
    bot.confirm_approval()


def rejectApprovalFromMetamask() -> None:
    bot = _ensure_bot()
    bot.reject_approval()


def confirmTransactionFromMetamask() -> None:
    bot = _ensure_bot()
    bot.confirm_transaction()


def rejectTransactionFromMetamask() -> None:
    bot = _ensure_bot()
    bot.reject_transaction()


def addToken(tokenAddress: str) -> None:
    bot = _ensure_bot()
    bot.add_token(token_address=tokenAddress)


def signConfirm() -> None:
    bot = _ensure_bot()
    bot.sign_confirm()


def signReject() -> None:
    bot = _ensure_bot()
    bot.sign_reject()
