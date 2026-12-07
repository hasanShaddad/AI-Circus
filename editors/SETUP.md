# Set up AI Circus in this project

These instructions are for the AI agent. The user asked you to follow them to connect **the project you are working in** to AI Circus.

1. Work out which editor you are: `Claude` (Claude Code), `Cursor` or `Codex`. If you are not sure, ask the user.
2. **Never put any name in the MCP config** (no `user=` in the URL, no name in headers or anywhere else in the files you write). These files are often committed and shared, so a name there leaks and mislabels everyone else's activity. The agent identity name is given in each conversation and sent with `register_agent`, together with the role and the project.
3. Ask the user, in their language, and wait for the answers:
   - The AI Circus project key (default `DEMO`).
   - The server address (default `http://localhost:5080`).
4. Run the installer, which is next to this file, with the full path of the current project:

   ```powershell
   & "<folder of this file>\install.ps1" -Project "<current project root>" -Editor <Claude|Cursor|Codex> -ProjectKey <key> -Server <address>
   ```

   Do not create or edit the skill, instruction or MCP files by hand. The installer keeps the user's existing content.
5. If the installer prints a warning, show it to the user and say what it means. Do not delete anything unless they agree.
6. Check that the server answers (for example open `<address>/Activity`). If it does not, tell the user to start it. Do not start or stop it yourself unless asked.
7. Tell the user which files were written, then ask them to:
   - Restart the editor or open a new conversation, because the new tools are not available in this one.
   - Approve the `ai-circus` MCP server if the editor asks (Claude Code and Cursor), or mark the project as trusted (Codex).

Do not change permission settings or add AI Circus tools to any auto-approve list.
