**English** · [Čeština](konektory-katalog.md)

# Connector catalogue for Claude

This is the shared part of Abyssa, the same for everyone. It says **which connectors exist, what they are for, how to connect them and how to
verify that they work**. What you have connected yourself is not written here. That belongs in your personal profile
(`%LOCALAPPDATA%\Gothelper\profil\konektory.md`), which the `/gothelper-nastaveni` guide fills in with you.

A **connector** (technically an MCP server, Model Context Protocol) is an add-on that lets Claude reach another service: read mail,
look at a calendar, open a page in a browser. Without one, Claude sees only the files and commands on your computer.

To add a connector that suits everyone, edit this file in Abyssa's repository (and its Czech version). A connector only you
use (a company system, your own script) belongs in your profile.

## How to read each item
- **What for**: what Claude can do with it, with an example.
- **Setup**: the steps you do (signing in, consent) and the ones Claude does (a command).
- **Check**: one safe trial call that changes nothing.
- **Watch out**: what the connector gets access to and what it can do in your name.

## General rules
- **Give each connector only as much access as you need.** If reading is enough, don't allow writing.
- **Never put passwords or keys in the chat or the profile.** Signing in happens in the browser or in `/mcp`. A key you need to handle by hand
  belongs in a password manager or an environment variable. The profile only says *where* it is stored.
- **Each Claude account has its own connectors.** If you have two accounts in Abyssa (`~/.claude` and, say, `~/.claude-work`), connect
  claude.ai connectors on each one separately. Local MCP servers with the `user` scope exist only in the account where you add them.
- **Check at any time:** type `/mcp` in Claude Code. You see the list of connectors and the state of each (connected, needs sign-in, error).
- **Company account:** the organisation's admin can allow or block connectors. If one can't be turned on, ask them, not Claude.

---

## 1. Basics

### Abyssa (gothelper)
- **What for:** Claude sees your quests, sends cards with questions, puts files into Downloads, continues in a new session. Without it
  Abyssa can't see what your sessions are doing.
- **Setup:** in Abyssa, menu → *Settings and tools → Settings → First setup and connections…* → turn on the **local connector for Claude Code**. Then in the project's terminal
  `python3 <Abyssa's folder>/connector/connect.py install` (add `--global` for all projects at once). Open a new Claude Code session.
- **Check:** `python3 ~/.gothelper/connect.py doctor` ends with “Všechno sedí” (everything fits); `/mcp` lists `gothelper`.
- **Watch out:** it runs only on your computer and sends nothing out (the README describes the exceptions in its section on what Gothelper reads, writes and sends).

### GitHub (the `gh` command)
- **What for:** Claude opens a pull request, reads review comments, looks at why tests failed on GitHub.
- **Setup:** install GitHub CLI (cli.github.com), then run `gh auth login` in the terminal yourself (you sign in in the browser).
- **Check:** `gh auth status`.
- **Watch out:** Claude can then push and comment in your name. Abyssa's rules require your consent for pushing and merging.

---

## 2. Connectors from claude.ai (through your Claude account)
You turn them on once on the web, and Claude Code picks them up by itself when you are signed in to it with the same account.

**Setup (the same for everything in the table):**
1. On claude.ai open *Settings → Connectors* (claude.ai/settings/connectors) and click *Connect* next to the service.
2. Sign in to the service and confirm what Claude may access.
3. Type `/mcp` in Claude Code. The service is listed as `claude.ai <name>`. If it says “needs authentication”, select it and choose *Authenticate*.

**Check:** ask Claude for one read, such as “list the subjects of my last three e-mails” or “what is in my calendar tomorrow”.

| Connector | What for, example | Watch out |
|---|---|---|
| Gmail | find an e-mail, summarise a thread, prepare a draft reply | reads all your mail |
| Google Calendar | what I have tomorrow, find a free slot | can create and change events |
| Google Drive, Docs, Sheets, Slides | find and read a document, edit a spreadsheet | access to files on Drive |
| Slack | find what was discussed in a channel, summarise a thread | can write messages in your name |
| Notion | find and edit a page | |
| Atlassian (Jira, Confluence) | the team's tasks and documentation | |
| Linear, Asana, monday.com | tasks and projects | |
| HubSpot | customers and deals | customers' personal data |
| Intercom | help articles and conversations with customers | customers' personal data |
| Figma, Canva | designs and graphics | |
| Box | company files | |

The connectors on offer at claude.ai change. What you see in *Settings → Connectors* applies, the table is only for orientation.

---

## 3. Local MCP servers (they run on your computer)
You add them with `claude mcp add`. The **scope** (`--scope`) says where the connector applies:
- `local` (default): only in the current folder and only for you,
- `user`: in all your projects,
- `project`: written to `.mcp.json` in the repository, so everyone who uses the repository gets it. Only after agreeing with the team.

**Check:** `/mcp` in a new session (the server must be “connected”) and one trial call.
**Removing:** `claude mcp remove <name> --scope <scope>`.

### Browser (Playwright)
- **What for:** Claude opens a page, clicks, fills in a form, takes a screenshot. Useful for checking a website you are working on.
- **Setup:** needs Node.js. `claude mcp add --scope user playwright -- npx @playwright/mcp@latest`
- **Check:** “open example.com and tell me the heading of the page”.
- **Watch out:** the browser is separate from yours and not signed in. Don't sign in to pages with your account through the chat.

### Google Analytics (Google's official server)
- **What for:** traffic, sources, conversions. For example “how many people came from ads last week”.
- **Setup:** follow the README of the `googleanalytics/google-analytics-mcp` project on GitHub. It needs Python (`pipx`) and signing in with
  `gcloud auth application-default login` with read-only access to Analytics.
- **Check:** “list my Analytics accounts and properties”.
- **Watch out:** read only. The sign-in stays in `gcloud`, not in the profile.

### A company server or your own
- If your company has its own MCP server or tool (an internal system, a database), whoever manages it provides the instructions.
- Write it into your profile as a separate item with the same lines (what for, setup, check, watch out). It belongs here only if everyone uses it.
- For a server that touches live data (production), note in your profile what Claude may do without asking and what it may not.

---

## 4. A browser with your sign-ins, and the desktop

### Claude in Chrome
- **What for:** Claude works in your real Chrome, where you are signed in (admin pages, spreadsheets, tools without a connector).
- **Setup:** the Claude in Chrome extension from the Chrome Web Store, signed in with the same account. Then `/chrome` in Claude Code.
- **Check:** “look at which tabs I have open”.
- **Watch out:** it acts in your name everywhere you are signed in. For every action other than reading, have it tell you what it will do.

### Desktop screenshot (Abyssa)
- **What for:** Claude looks at what you see on the screen (an error message in another program).
- **Setup:** none, it is part of Abyssa's connector (`mcp__gothelper__screenshot`). You allow each capture on a card.
- **Watch out:** the picture contains everything that is on the screen at that moment.
