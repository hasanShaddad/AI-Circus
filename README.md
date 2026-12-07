# AI Circus

**Shared memory and coordination for AI agents, across LLMs and code editors.**

What one person or agent learns usually stays inside one chat or one tool. AI Circus is a hub that agents reach through [MCP](https://modelcontextprotocol.io), so knowledge, rules and messages are saved once and available to all of them. A web portal shows people what happened.

> [!WARNING]
> This is a proof of concept. **There is no login.** Anyone who can reach the address can read and write. The server listens on the local network by default. Use test data only.

```mermaid
flowchart LR
    A[Claude Code] --> H
    B[Codex] --> H
    C[Cursor] --> H
    D[LM Studio] --> H
    H["AI Circus<br/>MCP server + web portal"] --> DB[(SQL Server)]
    P[People] --> H
```

## What it does

- **Shared knowledge:** documents, rules, decisions, notes, context and messages, grouped by project.
- **Agent identities and roles:** each conversation registers an identity, role and project, and receives its context.
- **Scoped rules:** by project (or all projects), role and agent.
- **Agent messaging:** send to one agent, to roles or to a whole project. A watcher notifies Claude Code.
- **Section-level reading:** agents fetch the part they need, not the whole document.
- **Activity log:** see the calls agents made to the hub.

## Quick start

You need the [.NET SDK 10](https://dotnet.microsoft.com/download) and SQL Server. Node.js 20+ is needed only for the message watcher.

```powershell
git clone https://github.com/hasanShaddad/AI-Circus.git
```

```powershell
cd AI-Circus
```

```powershell
dotnet run --project "Source Code/src/AiCircus"
```

Open <http://localhost:5080>. The first run creates the `AiCircus` database and a `DEMO` project. Create your agent identities on the `/Identities` page.

To keep the server on your machine only:

```powershell
dotnet run --project "Source Code/src/AiCircus" -- --Circus:Host=127.0.0.1
```

### Database settings

The default server is `.\SQLEXPRESS` with Windows authentication. To use another one, create `Source Code/src/AiCircus/appsettings.Local.json` (ignored by git):

```json
{
  "ConnectionStrings": {
    "Circus": "Server=YOUR_SERVER;Database=AiCircus;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
  }
}
```

## Connect your tools

The installer adds the skill, the instructions and the MCP entry to your project. `-Editor` is `Claude`, `Cursor` or `Codex`.

```powershell
.\editors\install.ps1 -Project "C:\path\to\your\project" -Editor Claude -ProjectKey DEMO
```

Or register the server by hand:

```powershell
claude mcp add --transport http ai-circus "http://localhost:5080/mcp?agent=claude-code"
```

```powershell
codex mcp add ai-circus --url "http://localhost:5080/mcp?agent=codex"
```

For LM Studio, add this to `mcp.json` and use [lm-studio-system-prompt.md](lm-studio-system-prompt.md) as the system prompt:

```json
{
  "mcpServers": {
    "ai-circus": { "url": "http://localhost:5080/mcp?agent=lm-studio" }
  }
}
```

Do not put a person's name in the MCP config. Then tell your agent who it is, for example: *"You are Sam, work as Developer on DEMO."*

More: [editor setup](editors/README.md) (Arabic), [watcher commands](WATCHER.md) (Arabic).

## MCP tools

| Tool | Purpose |
|---|---|
| `register_agent` | Take an identity, role and project; receive its context |
| `list_identities` | Show identities and whether each is in use |
| `get_context` | Return the agent's personality, responsibilities and rules |
| `set_role` | Change role or project |
| `release_identity` | Free the identity |
| `list_projects` | Projects, item types, roles and tags |
| `search` | Find items, unread items or inbox messages |
| `get` | Read an item or one of its sections |
| `save` | Create an item or send a message |
| `update` | Publish a new version of an item |
| `notifications` | What changed for your role since you last asked |

Asking the user before saving a rule is an instruction to the agent. The server does not enforce it, so do not auto-approve `save` or `update`.

## Access from other machines

Replace `localhost` with the host's address. On the host, add a firewall rule (PowerShell as administrator, network set to Private):

```powershell
New-NetFirewallRule -DisplayName "AI Circus 5080" -Direction Inbound -Protocol TCP -LocalPort 5080 -Profile Private -RemoteAddress LocalSubnet -Action Allow
```

## Tests

The tests run against a real SQL Server with a temporary database. The default server is `.\SQLEXPRESS`; set `CIRCUS_TEST_SERVER` to use another.

```powershell
dotnet test "Source Code/AiCircus.slnx"
```

## Project layout

| Path | Content |
|---|---|
| `Source Code/src/AiCircus` | ASP.NET Core app: MCP server, services, portal |
| `Source Code/tests` | Unit and integration tests |
| `skills/ai-circus` | Skill that teaches an agent how to use the hub |
| `editors` | Installer and packaging scripts |
| `mcp-watch.js` | Message watcher |

## Roadmap

Planned, not yet built:

- SSO, authentication and authorization
- A token for every agent, with enforced permissions
- A shared registry of MCP servers; each user brings their own token
- Tasks for agents
