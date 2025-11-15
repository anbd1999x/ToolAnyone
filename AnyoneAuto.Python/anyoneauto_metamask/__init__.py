"""MetaMask Selenium automation helpers mirroring the reference project."""

from .bot import (
    MetaMaskBot,
    MetaMaskBotConfig,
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
    DEFAULT_EXTENSION_ID,
    DEFAULT_EXTENSION_PATH,
    DEFAULT_USER_DATA_DIR,
    DEFAULT_CHROME_BINARY,
)

__all__ = [
    "MetaMaskBot",
    "MetaMaskBotConfig",
    "launchSeleniumWebdriver",
    "metamaskSetup",
    "changeMetamaskNetwork",
    "connectToWebsite",
    "confirmApprovalFromMetamask",
    "rejectApprovalFromMetamask",
    "confirmTransactionFromMetamask",
    "rejectTransactionFromMetamask",
    "addToken",
    "signConfirm",
    "signReject",
    "DEFAULT_EXTENSION_ID",
    "DEFAULT_EXTENSION_PATH",
    "DEFAULT_USER_DATA_DIR",
    "DEFAULT_CHROME_BINARY",
]






