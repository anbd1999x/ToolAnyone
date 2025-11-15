# MetaMask Automation (Python)

This Python helper reproduces the Selenium flows from
[`selenium_metamask_automation`](https://github.com/javerianadeem/selenium_metamask_automation/blob/master/selenium_metamask_automation/__init__.py)
while updating the code for Selenium 4 and wiring it to the bundled
`AnyoneAuto.Python/crx/origin.crx` MetaMask build.

## Features

- Launch Chrome with MetaMask pre-loaded from `crx/origin.crx`.
- Persist browser state in `chrome-user-data` so MetaMask settings survive runs.
- Import a wallet from a recovery phrase and navigate MetaMask UI flows.
- Change networks, connect sites, approve/reject approvals or transactions.
- Add custom tokens and handle signature prompts.

All functions keep the same names as the reference project so existing scripts
can migrate easily.

## Setup

```powershell
cd AnyoneAuto.Python
python -m venv .venv
.venv\Scripts\Activate.ps1
pip install -r requirements.txt
```

## Usage

Chrome launches with:
- The MetaMask extension from `crx/origin.crx`.
- User data stored in `chrome-user-data` (overridable with `--user-data-dir`).
- A default Chrome binary at `D:\download\chrome-win64\chrome-win64\chrome.exe` (override with
  `--chrome-binary`).

Run the interactive menu:

```powershell
python main.py
```

Additional switches:

- `--extension` to point at another MetaMask package or unpacked directory.
- `--user-data-dir` to change where the Chrome profile is stored.
- `--chrome-binary` if your Chrome/Chromium executable lives somewhere else.

For automation scenarios you can import the package directly:

```python
from anyoneauto_metamask import launchSeleniumWebdriver, metamaskSetup

# Supply overrides if you do not want the defaults

driver = launchSeleniumWebdriver(
    extensionPath=r"D:\\code\\AnyoneAuto\\AnyoneAuto.Python\\crx\\origin.crx",
    userDataDir=r"D:\\code\\AnyoneAuto\\AnyoneAuto.Python\\chrome-user-data",
    chromeBinary=r"C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe",
)
metamaskSetup("seed words here", "password")
```

Remember to close the webdriver once done:

```python
driver.quit()
```

## Notes

- The script keeps the same element locators as the reference project. If the
  MetaMask UI changes, selectors may need to be updated.
- Many actions rely on MetaMask opening popups/tabs in a predictable order (the
  same assumption as the original script). If Chrome handles windows
  differently, adjust the helper functions accordingly.
