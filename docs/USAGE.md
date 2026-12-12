# Usage: how to work with Claude and Citavi

## The principle in one sentence

Citavi runs on your Windows computer, Claude (the desktop app or Claude Code **on the same computer**) gets
access to it through the add-on, and you tell Claude in plain language what should happen in Citavi.

```
You ──chat──► Claude Desktop ──► citavi-mcp ──► add-on in Citavi ──► local project or cloud project
```

## One-time setup

1. Install according to [INSTALLATION.md](INSTALLATION.md) (one script, about 10 minutes).
2. Restart Claude Desktop. Under *Settings > Developer* (or in the tools menu of the chat input field) the
   server **citavi** appears.

## Every time

1. **Start Citavi and open the project**, local or cloud. Citavi may run minimized in the background.
2. Open **Claude Desktop** and get going. At the first tool call, Claude asks whether it may use the tool.
   For read tools you can choose *Always allow*; for write tools, confirming each call is worthwhile at first.

> This connection only works from Claude **on your computer**. A Claude session in the cloud cannot reach
> your Citavi.

## Examples of what you can say

**Connection and overview**
- "Check the connection to Citavi."
- "Which projects are open in Citavi?" → "Work with the project *Thesis Cloud*."

**References**
- "Import the DOI 10.1016/j.procir.2021.11.123 and file it under Chapter 2 > Variant management."
- "Create the book *Production Management* by Günther Schuh, Springer, Berlin 2012."
- "Find all references by Schuh after 2015 and show me the list."
- "Add the keyword *complexity costs* to the reference *…*."

**Knowledge items and categories**
- "For *Schuh 2012*, create a verbatim quotation from page 45: '…', core statement 'Variety drives overhead costs', category *Chapter 1 > Cost effects*."
- "Create the categories *Chapter 2 > Measures > Design* and *Chapter 2 > Measures > Process*."
- "File all knowledge items containing the word *platform* under the category *Chapter 2 > Measures*."

**PDFs**
- "Attach C:\Users\&lt;name&gt;\Downloads\paper.pdf to the reference *…*."
- "Which PDFs in the cloud project are missing on this computer?"
- "Download all PDFs from the category *Chapter 1* and save them in D:\Thesis\Literature\Chapter1."
- "Download all PDFs my colleague uploaded, with the file names *Author Year - Title*."

**Citation style**
- "Which citation style is set?" / "Switch to the style *APA 7th*." (experimental)

## Cloud projects

- The add-on works with **local and cloud projects** alike, as long as the project is open in the Citavi
  desktop app. You must be signed in to Citavi with your Citavi account and be a member of the cloud project.
- New references, knowledge items and attachments that Claude creates are synchronized to the cloud by Citavi
  as usual.
- **PDFs from other computers or people:** Citavi normally only downloads cloud attachments when they are
  opened. `download_attachments` asks Citavi to do it right away and then copies the file to your target
  folder. Result per file:
  - `downloaded`: was only in the cloud, now local
  - `copied`: was already local, was copied
  - `already_there`: already identical in the target folder
  - `not_available`: Citavi did not deliver the file. Open the PDF once in Citavi (Citavi then downloads
    it) and repeat the command. Please post the message in an issue so the automation can be improved.
- Default target folder: `Documents\citavi-mcp\Downloads`. Change it in
  `%APPDATA%\citavi-mcp\bridge.json`, e.g. `"downloadFolder": "D:\\Thesis\\Literature"`.
- **Not possible:** access to cloud projects without the Citavi app running. Citavi offers no official
  interface for that. *Citavi Web* (browser only) is not supported either.

## Good habits

- **Back up** before bigger actions (Citavi: *File > Create backup*). For cloud projects, Citavi also provides
  its own backups.
- **Search first, then create** ("Does the reference already exist?"). Claude is instructed to check for
  duplicates.
- **Take warnings seriously.** If Claude reports `warnings`, something was only partly taken over.
- Allow reading only: `"readOnly": true` in `bridge.json` (downloads remain allowed because they do not
  change the project).

## If something does not work

1. "Check the connection to Citavi." The error message usually already says what the cause is.
2. The *Troubleshooting* table in [INSTALLATION.md](INSTALLATION.md).
3. Open an issue (template *Report a bug*) with the message and the last lines of
   `%APPDATA%\citavi-mcp\bridge.log`.
