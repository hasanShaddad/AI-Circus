<#
Builds dist/ai-circus-kit.zip: everything a project needs to connect to AI Circus.
Run again after any change to the skill, the agent instructions, the watcher or the installer.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$kit = Join-Path $dist 'ai-circus-kit'
$zip = Join-Path $dist 'ai-circus-kit.zip'

if (Test-Path -LiteralPath $kit) { Remove-Item -LiteralPath $kit -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $kit 'skills/ai-circus') | Out-Null
Copy-Item (Join-Path $root 'skills/ai-circus/SKILL.md') (Join-Path $kit 'skills/ai-circus/SKILL.md')
Copy-Item (Join-Path $root 'agent-instructions.md') $kit
Copy-Item (Join-Path $root 'mcp-watch.js') $kit
Copy-Item (Join-Path $root 'package.json') $kit
Copy-Item (Join-Path $PSScriptRoot 'install.ps1') $kit
Copy-Item (Join-Path $PSScriptRoot 'SETUP.md') $kit
Copy-Item (Join-Path $PSScriptRoot 'PACKAGE-README.md') (Join-Path $kit 'README.md')

Compress-Archive -Path $kit -DestinationPath $zip -Force
Remove-Item -LiteralPath $kit -Recurse -Force
Write-Host "Built $zip"
