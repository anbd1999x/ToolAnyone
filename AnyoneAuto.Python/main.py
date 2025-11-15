from __future__ import annotations

import argparse
from dataclasses import dataclass
from pathlib import Path
from typing import Callable, Optional

from anyoneauto_metamask import (
    DEFAULT_CHROME_BINARY,
    DEFAULT_EXTENSION_PATH,
    DEFAULT_USER_DATA_DIR,
    addToken,
    changeMetamaskNetwork,
    confirmApprovalFromMetamask,
    confirmTransactionFromMetamask,
    connectToWebsite,
    launchSeleniumWebdriver,
    metamaskSetup,
    rejectApprovalFromMetamask,
    rejectTransactionFromMetamask,
    signConfirm,
    signReject,
)
from selenium.webdriver.remote.webdriver import WebDriver


Action = Callable[["AutomationContext"], None]


@dataclass
class AutomationContext:
    extension_path: Path
    user_data_dir: Path
    chrome_binary_path: Optional[Path]
    driver: Optional[WebDriver] = None

    def __post_init__(self) -> None:
        self.extension_path = self.extension_path.expanduser().resolve(strict=False)
        self.user_data_dir = self.user_data_dir.expanduser().resolve(strict=False)
        if self.chrome_binary_path:
            self.chrome_binary_path = self.chrome_binary_path.expanduser().resolve(strict=False)

    def launch_browser(self) -> None:
        """Open Chrome with the configured MetaMask extension."""
        if not self.extension_path.exists():
            print(f"MetaMask extension not found at: {self.extension_path}")
            return

        if self.chrome_binary_path and not self.chrome_binary_path.exists():
            print(f"Chrome binary not found at: {self.chrome_binary_path}")
            return

        try:
            self.driver = launchSeleniumWebdriver(
                extensionPath=str(self.extension_path),
                userDataDir=str(self.user_data_dir),
                chromeBinary=str(self.chrome_binary_path) if self.chrome_binary_path else None,
            )
            self.user_data_dir.mkdir(parents=True, exist_ok=True)
            print("Chrome launched with MetaMask extension loaded.")
        except Exception as exc:  # noqa: BLE001
            print(f"Failed to launch Chrome: {exc}")
            self.driver = None

    def ensure_driver(self) -> bool:
        if self.driver is None:
            print("Launch the browser first (option 1).")
            return False
        return True

    def close_browser(self) -> None:
        if self.driver is not None:
            print("Closing browser session...")
            self.driver.quit()
            self.driver = None


@dataclass
class MenuItem:
    key: str
    description: str
    handler: Action


def import_wallet(ctx: AutomationContext) -> None:
    if not ctx.ensure_driver():
        return
    recovery = input("Secret recovery phrase: ")
    password = input("Wallet password: ")
    metamaskSetup(recoveryPhrase=recovery, password=password)


def change_network(ctx: AutomationContext) -> None:
    if not ctx.ensure_driver():
        return
    network = input("Network name: ")
    changeMetamaskNetwork(network)


def connect_site(ctx: AutomationContext) -> None:
    if not ctx.ensure_driver():
        return
    connectToWebsite()


def approval_action(confirm: bool) -> Action:
    def _inner(ctx: AutomationContext) -> None:
        if not ctx.ensure_driver():
            return
        if confirm:
            confirmApprovalFromMetamask()
        else:
            rejectApprovalFromMetamask()

    return _inner


def transaction_action(confirm: bool) -> Action:
    def _inner(ctx: AutomationContext) -> None:
        if not ctx.ensure_driver():
            return
        if confirm:
            confirmTransactionFromMetamask()
        else:
            rejectTransactionFromMetamask()

    return _inner


def add_token(ctx: AutomationContext) -> None:
    if not ctx.ensure_driver():
        return
    address = input("Token contract address: ")
    addToken(address)


def sign_action(confirm: bool) -> Action:
    def _inner(ctx: AutomationContext) -> None:
        if not ctx.ensure_driver():
            return
        if confirm:
            signConfirm()
        else:
            signReject()

    return _inner


MENU_ITEMS = [
    MenuItem("1", "Launch Chrome with MetaMask", lambda ctx: ctx.launch_browser()),
    MenuItem("2", "Import wallet (recovery phrase + password)", import_wallet),
    MenuItem("3", "Change MetaMask network", change_network),
    MenuItem("4", "Connect current site", connect_site),
    MenuItem("5", "Confirm approval", approval_action(True)),
    MenuItem("6", "Reject approval", approval_action(False)),
    MenuItem("7", "Confirm transaction", transaction_action(True)),
    MenuItem("8", "Reject transaction", transaction_action(False)),
    MenuItem("9", "Add custom token", add_token),
    MenuItem("10", "Sign message (confirm)", sign_action(True)),
    MenuItem("11", "Sign message (reject)", sign_action(False)),
]


def display_menu(ctx: AutomationContext) -> None:
    print(f"Using MetaMask extension at: {ctx.extension_path}")
    print(f"Chrome user data directory: {ctx.user_data_dir}")
    print(
        f"Chrome binary: {ctx.chrome_binary_path or DEFAULT_CHROME_BINARY}"
    )

    actions = {item.key: item for item in MENU_ITEMS}

    while True:
        print("\nMetaMask automation menu:")
        for item in MENU_ITEMS:
            print(f" {item.key.rjust(2)} - {item.description}")
        print(" 0  - Exit")

        choice = input("Select option: ").strip()
        if choice == "0":
            break

        action = actions.get(choice)
        if action is None:
            print("Invalid selection.")
            continue

        try:
            action.handler(ctx)
        except Exception as exc:  # noqa: BLE001
            print(f"Action failed: {exc}")

    ctx.close_browser()


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="MetaMask automation utility (Python port)")
    parser.add_argument(
        "--extension",
        type=Path,
        default=DEFAULT_EXTENSION_PATH,
        help="Path to the MetaMask extension (.crx or unpacked directory).",
    )
    parser.add_argument(
        "--user-data-dir",
        type=Path,
        default=DEFAULT_USER_DATA_DIR,
        help="Directory for Chrome user data (persist MetaMask state).",
    )
    parser.add_argument(
        "--chrome-binary",
        type=Path,
        help="Optional path to a Chrome/Chromium executable if you want to override the default.",
    )
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)

    context = AutomationContext(
        extension_path=args.extension,
        user_data_dir=args.user_data_dir,
        chrome_binary_path=args.chrome_binary,
    )

    try:
        display_menu(context)
    except KeyboardInterrupt:
        print("\nInterrupted. Cleaning up...")
        context.close_browser()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
