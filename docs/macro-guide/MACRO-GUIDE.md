# Controlling Citavi with Claude through a Citavi macro

With citavi-mcp, Claude works directly in your Citavi. Claude creates references, attaches PDFs, reads sources and
records knowledge items with highlights in the PDF. This guide describes option C: the connection is started
through Citavi's macro feature. Nothing is installed in program folders. You set everything up once and then start
the connection with a few clicks.

::: note
**Start again in every Citavi session.** The connection only runs while Citavi is open. After every restart of
Citavi you start the macro again (part 2, about 1 minute). If the connection should start by itself permanently,
the IT of your institution can install the add-on once (option B, its own guide in the package
`citavi-mcp-<version>-AddOn.zip`). Before using it on a work computer, clarify whether Citavi macros and Claude may
be used under your institution's rules.
:::

## What you need

- Citavi 6 on your computer and a Citavi project
- Claude Desktop with your account
- the package `citavi-mcp-<version>-Macro.zip` from the [releases](https://github.com/osmndrmz/citavi-mcp/releases)
- Python 3.12, which you install in step A if it is missing

## Part 1: set up once (about 10 minutes)

### A. Install Python 3.12

1. On [python.org/downloads](https://www.python.org/downloads/), download and start the installer for Python 3.12
   (Windows, 64-bit).
2. In the first window, untick **Use admin privileges when installing py.exe**. That way Python is installed only
   for your user account. If Python is already on your computer or IT provides it, skip step A.
3. Click **Install Now** and wait until "Setup was successful" appears.

### B. Unpack the package and set up

1. Unpack the package with a right-click and **Extract All**, for example into the Downloads folder.
2. In the unpacked folder, double-click **Setup**, the file of type *Windows Command Script*.

::: note
`Setup` starts the Python program `setup.py` from the package. It places everything in your user profile and does
not change any system settings. If Windows shows a notice about the origin of the file, check that the package
comes from the official releases and that its checksum matches. If in doubt, ask your institution's IT.
:::

A black window shows the progress. At the end it says:

```
Claude Desktop: registered in ...\Claude\claude_desktop_config.json (backup .bak). Please restart Claude Desktop.

Done. Start the macro once in every Citavi session:
  Citavi > Tools > Macro Editor (Alt+F11) > Open: C:\Users\<name>\AppData\Roaming\citavi-mcp\StartCitaviMcpBridge.cs > Run (F5)

Press any key to continue . . .
```

If a red error message appears instead, the table at the end of this guide helps.

3. Press a key; the window closes.
4. Quit Claude Desktop completely, also in the notification area at the bottom right next to the clock
   (right-click the Claude icon, **Quit**), and start it again.

## Part 2: in every Citavi session (about 1 minute)

The connection runs as long as Citavi is open. After every restart of Citavi, you start the macro once again.

### Open the project

Start Citavi and open your project in the start window.

### Open the macro editor

In the menu **Tools**, click **Macro Editor**. The keyboard shortcut **Alt+F11** is faster.

### Open the file

In the macro editor, click **File** and **Open**.

Paste this text into the field **File name** and click **Open**:

```
%APPDATA%\citavi-mcp\StartCitaviMcpBridge.cs
```

::: note
From the second time on, the dialog opens the right folder directly. Then a double-click on
**StartCitaviMcpBridge.cs** is enough.
:::

### Run

Click **Run** or press **F5**.

### Confirm

Close the message "citavi-mcp bridge started (port 8765)" with **OK**. You can then close the macro editor.
The connection keeps running until you quit Citavi.

## Part 3: working with Claude

In Claude Desktop, just write in normal sentences. For example:

| You write | Claude does |
|---|---|
| Check the connection to Citavi. | shows the open project and the number of references |
| Open the project "Final thesis". | opens another project from your Citavi list |
| Create the reference with the DOI 10.1080/00207540210157178 and attach the PDF from my Downloads folder. | looks up the data through Citavi, creates the reference, uploads the PDF |
| Read the PDF of Yamashina 2002 completely once and create the important passages as indirect quotations in the category "Cost effects". | reads the source, highlights the passages in the PDF and creates the knowledge items |
| Look for duplicates in the project. | lists duplicate references |

::: note
Claude follows fixed citation rules. It only quotes from the main text, never from the abstract. Sentences that
themselves cite another source are not quoted; Claude names the primary source to you instead. Claude only
deletes and merges after your explicit approval.
:::

## If something does not work

| Message or problem | Solution |
|---|---|
| Claude reports "Citavi is not reachable" | Citavi was restarted. Run part 2 again. |
| Message "No Citavi project window found" | Open a project first, then run the macro. |
| Message "citavi-mcp bridge is already running" | Everything is fine, the connection is already up. |
| Setup reports "Python 3.12 was not found" | Do step A, then double-click **Setup** again. |
| Claude does not know any Citavi tools | Quit Claude Desktop completely, also in the notification area, and restart it. |

For other questions, please open an [issue](https://github.com/osmndrmz/citavi-mcp/issues).
