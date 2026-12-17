#!/usr/bin/env pwsh
# The in-place sed guard every harness's pre-tool hook calls: on Windows an agent shell command must
# not run `sed -i`. Git Bash's sed opens files in text mode and writes every line back LF, so a
# CRLF checkout (.gitattributes: *.cs eol=crlf) turns into a file git lists as modified with an
# empty diff, and Land.ps1 then refuses the tree as uncommitted. Edit repo text with the Edit tool.
#
# Only an invocation is blocked: sed at a statement start (after VAR=value assignments, xargs or a
# find -exec), with an in-place option (-i, -i.bak, -Ei, --in-place). `sed -b -i` (--binary) keeps
# the CRs and passes, though a line it inserts is still a bare LF. A mention (grep "sed -i") passes.
# On Linux and macOS sed keeps the CR, so the guard allows everything there.
#
# Pure ASCII on purpose (PROJECT_CONTEXT.md). Exit code 2 blocks, which is what a PreToolUse hook
# needs.
#
# Usage:
#   <hook payload on stdin> | ./scripts/CheckShellEdit.ps1
#   ./scripts/CheckShellEdit.ps1 -Command "sed -i 's/a/b/' CSVM/src/x.cs"
#   ./scripts/CheckShellEdit.ps1 -SelfTest
[CmdletBinding()]
param(
    [string]$Command,
    [switch]$SelfTest
)

# $true when $CommandLine runs sed in place without --binary.
function Test-InPlaceSed {
    param([string]$CommandLine)
    foreach ($statement in [regex]::Split($CommandLine, '&&|\|\||[;|\r\n]')) {
        $s = $statement.Trim()
        $exec = [regex]::Match($s, '(^|\s)-exec(dir)?\s+(.*)$')
        if ($exec.Success) { $s = $exec.Groups[3].Value }
        $s = $s -replace '^(\w+=\S*\s+)+', ''
        $s = $s -replace '^xargs(\s+-\S+)*\s+', ''
        $m = [regex]::Match($s, '^(\S*/)?sed(\.exe)?\s+(.*)$')
        if (-not $m.Success) { continue }
        $args_ = ' ' + $m.Groups[3].Value
        $inPlace = $args_ -match '\s(-[a-zA-Z]*i\S*|--in-place\S*)(\s|$)'
        $binary = $args_ -match '\s(-[a-zA-Z]*b[a-zA-Z]*|--binary)(\s|$)'
        if ($inPlace -and -not $binary) { return $true }
    }
    return $false
}

if ($SelfTest) {
    $failed = 0
    $cases = @(
        @("sed -i 's/a/b/' CSVM/src/x.cs", $true),
        @("sed -i.bak 's/a/b/' x.cs", $true),
        @("sed -Ei 's/a/b/' x.cs", $true),
        @("sed --in-place 's/a/b/' x.cs", $true),
        @("sed -n -i 's/a/b/p' x.cs", $true),
        @("cd /z/CSVM && sed -i 's/a/b/' x.cs && git diff", $true),
        @("LC_ALL=C sed -i 's/a/b/' x.cs", $true),
        @("grep -l foo *.cs | xargs sed -i 's/a/b/'", $true),
        @("find . -name '*.cs' -exec sed -i 's/a/b/' {} +", $true),
        @("/usr/bin/sed -i 's/a/b/' x.cs", $true),
        @("sed -b -i 's/a/b/' x.cs", $false),
        @("sed --binary -i 's/a/b/' x.cs", $false),
        @("sed -bi 's/a/b/' x.cs", $false),
        @("sed -n 40,60p x.cs", $false),
        @("sed 's/a/b/' x.cs > y.cs", $false),
        @("cat x.cs | sed 's/-i/x/'", $false),
        @('grep -n "sed -i" docs/tooling.md', $false),
        @("echo sed -i", $false)
    )
    foreach ($c in $cases) {
        $got = Test-InPlaceSed -CommandLine $c[0]
        $mark = if ($got -eq $c[1]) { 'PASS' } else { $failed++; 'FAIL' }
        Write-Host ('  {0}  {1,-5}  {2}' -f $mark, $c[1], $c[0])
    }
    Write-Host ''
    Write-Host ('{0} passed, {1} failed' -f ($cases.Count - $failed), $failed)
    if ($failed -gt 0) { exit 1 }
    exit 0
}

if ($env:OS -ne 'Windows_NT') { exit 0 }
if (-not $Command -and [Console]::IsInputRedirected) {
    $raw = [Console]::In.ReadToEnd()
    if ($raw) {
        try { $Command = [string]($raw | ConvertFrom-Json).tool_input.command } catch { $Command = '' }
    }
}
if (-not $Command) { exit 0 }
if (-not (Test-InPlaceSed -CommandLine $Command)) { exit 0 }
[Console]::Error.WriteLine('BLOCKED: sed -i on Windows rewrites the whole file with LF line endings, so a CRLF checkout')
[Console]::Error.WriteLine('shows as modified with an empty diff and Land.ps1 refuses the tree. Edit the file with the Edit')
[Console]::Error.WriteLine('tool instead. For a file outside the repo, sed -b -i keeps the CRs.')
exit 2
