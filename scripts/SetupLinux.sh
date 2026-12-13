#!/usr/bin/env bash
# One-time development setup on Linux (Steam Deck / SteamOS included). Everything installs into
# the user's home or the git-ignored tools/, never the system: SteamOS's root is read-only and an
# update wipes it. Idempotent, so a rerun only fills what is missing.
#
#   PowerShell 7  ~/.local/opt/powershell, linked as ~/.local/bin/pwsh (the scripts and hooks)
#   .NET 10 SDK   ~/.dotnet, linked as ~/.local/bin/dotnet (the Godot.NET.Sdk build)
#   Godot 4.7     tools/godot/Godot_v4.7-stable_mono_linux_x86_64/, SHA-512 checked against the
#                 release's SHA512-SUMS.txt, the way .github/workflows/checks.yml does
#
# Then it builds CSVM/CSVM.sln, runs Godot's one-time headless import and installs the pre-push
# hook. ~/.local/bin must be on PATH (SteamOS's default profile puts it there).
#
# Usage: ./scripts/SetupLinux.sh
set -euo pipefail

PWSH_VERSION=7.7.0
DOTNET_CHANNEL=10.0
GODOT_RELEASE=4.7-stable
GODOT_BUILD=Godot_v4.7-stable_mono_linux_x86_64
GODOT_EXE=Godot_v4.7-stable_mono_linux.x86_64

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
bin="$HOME/.local/bin"
mkdir -p "$bin"

[ "$(uname -m)" = x86_64 ] || { echo "only x86_64 is set up here" >&2; exit 1; }
for tool in curl unzip tar sha512sum; do
    command -v "$tool" >/dev/null || { echo "missing $tool" >&2; exit 1; }
done

echo "== PowerShell $PWSH_VERSION"
pwsh_dir="$HOME/.local/opt/powershell"
if [ "$("$pwsh_dir/pwsh" -NoProfile -Command '$PSVersionTable.PSVersion.ToString()' 2>/dev/null)" != "$PWSH_VERSION" ]; then
    rm -rf "$pwsh_dir"
    mkdir -p "$pwsh_dir"
    curl -fsSL --retry 3 "https://github.com/PowerShell/PowerShell/releases/download/v$PWSH_VERSION/powershell-$PWSH_VERSION-linux-x64.tar.gz" \
        | tar xz -C "$pwsh_dir"
    chmod +x "$pwsh_dir/pwsh"
fi
ln -sf "$pwsh_dir/pwsh" "$bin/pwsh"

echo "== .NET $DOTNET_CHANNEL SDK"
dotnet_dir="$HOME/.dotnet"
if ! "$dotnet_dir/dotnet" --list-sdks 2>/dev/null | grep -q "^$DOTNET_CHANNEL\."; then
    mkdir -p "$repo/.scratch"
    curl -fsSL --retry 3 -o "$repo/.scratch/dotnet-install.sh" https://dot.net/v1/dotnet-install.sh
    bash "$repo/.scratch/dotnet-install.sh" --channel "$DOTNET_CHANNEL" --install-dir "$dotnet_dir"
    rm -f "$repo/.scratch/dotnet-install.sh"
fi
ln -sf "$dotnet_dir/dotnet" "$bin/dotnet"
export DOTNET_ROOT="$dotnet_dir"

echo "== Godot $GODOT_RELEASE .NET"
godot_dir="$repo/tools/godot"
godot="$godot_dir/$GODOT_BUILD/$GODOT_EXE"
if [ ! -x "$godot" ]; then
    mkdir -p "$godot_dir"
    base="https://github.com/godotengine/godot-builds/releases/download/$GODOT_RELEASE"
    (
        cd "$godot_dir"
        curl -fsSL --retry 3 -o "$GODOT_BUILD.zip" "$base/$GODOT_BUILD.zip"
        curl -fsSL --retry 3 -o SHA512-SUMS.txt "$base/SHA512-SUMS.txt"
        grep " \*\?$GODOT_BUILD.zip\$" SHA512-SUMS.txt | sed 's/ \*/  /' | sha512sum -c -
        unzip -q -o "$GODOT_BUILD.zip"
        chmod +x "$GODOT_BUILD/$GODOT_EXE"
        rm -f "$GODOT_BUILD.zip" SHA512-SUMS.txt
    )
fi

# Godot's Linux build logs an engine error on every font lookup without fontconfig.
if ! /sbin/ldconfig -p 2>/dev/null | grep -q 'libfontconfig\.so\.1' && [ ! -e /usr/lib/libfontconfig.so.1 ]; then
    echo "warning: no libfontconfig.so.1 -- RunCiSuites.ps1 refuses to start without it" >&2
fi

echo "== build"
cd "$repo"
"$dotnet_dir/dotnet" build CSVM/CSVM.sln --nologo -v quiet

echo "== Godot import (one-time)"
"$godot" --headless --path CSVM --import >/dev/null 2>&1 || "$godot" --headless --path CSVM --import

echo "== pre-push hook"
"$bin/pwsh" -NoProfile -File scripts/CheckPushGreen.ps1 -Install || echo "warning: pre-push hook not installed" >&2

case ":$PATH:" in *":$bin:"*) ;; *) echo "note: add $bin to PATH" ;; esac
echo "done. Godot: $godot"
