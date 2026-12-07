<#
Installs the AI Circus skill, instructions and MCP entry into a project, in the layout of one editor.

  .\install.ps1 -Project C:\work\my-app -Editor Claude -ProjectKey DEMO

From the unzipped package (an "ai-circus-kit" folder inside your project) -Project can be left out:

  .\ai-circus-kit\install.ps1 -Editor Claude -ProjectKey DEMO

The MCP config never contains a name: it is often committed and shared.
The agent takes its identity name, role and project in each conversation and sends them with register_agent.

Safe to run again: it replaces only its own files and its own block, and keeps everything else.
#>
param(
    [string] $Project,
    [Parameter(Mandatory)] [ValidateSet('Claude', 'Cursor', 'Codex')] [string] $Editor,
    [string] $ProjectKey = 'DEMO',
    [string] $Server = 'http://localhost:5080'
)
$ErrorActionPreference = 'Stop'

# In the package the files are next to this script; in the AI Circus repository they are one level up.
$packaged = Test-Path -LiteralPath (Join-Path $PSScriptRoot 'skills/ai-circus/SKILL.md')
$source = if ($packaged) { $PSScriptRoot } else { Split-Path -Parent $PSScriptRoot }
if (-not $Project) {
    if (-not $packaged) { throw 'Pass -Project <folder of your project>.' }
    # The project is the folder holding the kit, also when it was extracted as ai-circus-kit\ai-circus-kit.
    $Project = Split-Path -Parent $PSScriptRoot
    while ((Split-Path -Leaf $Project) -eq 'ai-circus-kit') { $Project = Split-Path -Parent $Project }
}

if (-not (Test-Path -LiteralPath $Project -PathType Container)) { throw "Project folder not found: $Project" }
$Project = (Resolve-Path -LiteralPath $Project).ProviderPath
$utf8 = [Text.UTF8Encoding]::new($false)

function Save-Text([string] $Path, [string] $Text) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path) | Out-Null
    [IO.File]::WriteAllText($Path, $Text, $utf8)
    Write-Host "  wrote $Path"
}
function Read-Text([string] $Path) { [IO.File]::ReadAllText($Path, $utf8) }

$layout = @{
    Claude = @{ Skills = '.claude/skills'; Agent = 'claude-code' }
    Cursor = @{ Skills = '.cursor/skills'; Agent = 'cursor' }
    Codex  = @{ Skills = '.agents/skills'; Agent = 'codex' }
}[$Editor]
$url = "$($Server.TrimEnd('/'))/mcp?agent=$($layout.Agent)"
$instructions = (Read-Text (Join-Path $source 'agent-instructions.md')).Replace('suggested project: DEMO', "suggested project: $ProjectKey").Trim()

Write-Host "AI Circus for $Editor -> $Project"

# 1. Skill (same content for every editor, different folder)
Save-Text (Join-Path $Project "$($layout.Skills)/ai-circus/SKILL.md") (Read-Text (Join-Path $source 'skills/ai-circus/SKILL.md'))

# 2. Always-on instructions
if ($Editor -eq 'Cursor') {
    $rule = "---`ndescription: AI Circus shared team knowledge`nalwaysApply: true`n---`n`n$instructions`n"
    Save-Text (Join-Path $Project '.cursor/rules/ai-circus.mdc') $rule
}
else {
    $file = Join-Path $Project $(if ($Editor -eq 'Claude') { 'CLAUDE.md' } else { 'AGENTS.md' })
    $start = '<!-- ai-circus:start -->'
    $end = '<!-- ai-circus:end -->'
    $block = "$start`n$instructions`n$end"
    $text = if (Test-Path -LiteralPath $file) { Read-Text $file } else { '' }
    $from = $text.IndexOf($start)
    $to = $text.IndexOf($end)
    if ($from -ge 0 -and $to -gt $from) {
        Save-Text $file ($text.Substring(0, $from) + $block + $text.Substring($to + $end.Length))
    }
    elseif ($text -match '(?m)^## AI Circus') {
        Write-Warning "$file already has an AI Circus section added by hand. Delete it and run again."
    }
    else {
        $head = if ($text.Trim()) { $text.TrimEnd() + "`n`n" } else { '' }
        Save-Text $file ($head + $block + "`n")
    }
}

# 3. Message watcher. It needs the Monitor tool, which only Claude Code has.
if ($Editor -eq 'Claude') {
    $watch = Join-Path $Project '.ai-circus'
    $script = (Read-Text (Join-Path $source 'mcp-watch.js')).Replace('http://localhost:5080/mcp', "$($Server.TrimEnd('/'))/mcp")
    Save-Text (Join-Path $watch 'mcp-watch.js') $script
    Save-Text (Join-Path $watch 'package.json') (Read-Text (Join-Path $source 'package.json'))
    Save-Text (Join-Path $watch '.gitignore') "node_modules/`n.agent-watch/`n"
    if (Get-Command npm -ErrorAction SilentlyContinue) {
        Write-Host '  installing the watcher dependency (npm)'
        npm install --prefix $watch --no-audit --no-fund
        if ($LASTEXITCODE -ne 0) { Write-Warning "npm install failed; the watcher will not run. Run it again: npm install --prefix `"$watch`"" }
    }
    else { Write-Warning 'Node.js/npm not found; the message watcher will not run. Install Node.js 20+ and run this again.' }
}

# 4. MCP server entry
if ($Editor -eq 'Codex') {
    $file = Join-Path $Project '.codex/config.toml'
    $text = if (Test-Path -LiteralPath $file) { Read-Text $file } else { '' }
    # Our own url line is rewritten, which also removes a developer name left by an older install.
    $table = '(?m)^(\[mcp_servers\.ai-circus\]?
url = )"[^"
]*"'
    if ($text -match $table) {
        Save-Text $file ([regex]::Replace($text, $table, { param($m) $m.Groups[1].Value + "`"$url`"" }))
    }
    elseif ($text -match '(?m)^\[mcp_servers\.ai-circus\]') {
        Write-Warning "$file has an [mcp_servers.ai-circus] table edited by hand; left unchanged. Remove any user= from its url."
    }
    else {
        $head = if ($text.Trim()) { $text.TrimEnd() + "`n`n" } else { '' }
        Save-Text $file ($head + "[mcp_servers.ai-circus]`nurl = `"$url`"`n")
    }
}
else {
    $file = Join-Path $Project $(if ($Editor -eq 'Claude') { '.mcp.json' } else { '.cursor/mcp.json' })
    $config = if (Test-Path -LiteralPath $file) { Read-Text $file | ConvertFrom-Json } else { [pscustomobject]@{} }
    if (-not $config.PSObject.Properties['mcpServers']) {
        $config | Add-Member -NotePropertyName mcpServers -NotePropertyValue ([pscustomobject]@{})
    }
    $entry = if ($Editor -eq 'Claude') { [pscustomobject]@{ type = 'http'; url = $url } } else { [pscustomobject]@{ url = $url } }
    $config.mcpServers | Add-Member -NotePropertyName 'ai-circus' -NotePropertyValue $entry -Force
    Save-Text $file (($config | ConvertTo-Json -Depth 32) + "`n")
}

Write-Host "Done. Open the project in $Editor and start a new conversation."
