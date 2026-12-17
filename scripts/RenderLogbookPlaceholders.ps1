# Renders the career logbook's placeholder art (PLAN-career-logbook B11) from the prototype.
#
# Each slot is one object of design D in analysis/career-ui-prototype/index.html, drawn by the
# prototype's own stylesheet (and, for the zeppelin cutaway, its own airship() drawing) in a
# headless Edge or Chrome on a transparent ground. Objects are drawn unrotated and without their
# words, except a stamp's word and the fixed markings of a dial or a chart's grid; the game writes
# the rest. The prototype draws at 1.2 times the 1067x600 authored space, so an object is scaled by
# 1/1.2 (0.75 inside the open log, which the prototype shrinks by a further 0.9), and the screenshot
# is taken at a device scale of 2: every file is twice its slot's authored size. A slot with
# several frames lays them left to right in one file.
#
# Every picture is a PNG with its own alpha, written as CSVM/data/logbook/<slot>.png.bin (the .bin
# keeps the editor from importing it), and slots.json beside them lists each slot's authored size,
# its frames, the rectangle of the object itself (outside it is margin and shadow) and the
# rectangles a page places text or other pictures by. A contact sheet of every slot is written to
# .scratch/logbook-placeholders/contact.png. Nothing of the original game is read.
#
# The page loads the prototype's Google Fonts; offline, the browser falls back to Arial Narrow for
# the few words drawn. The browser runs headless with its own profile under .scratch.
#
# Pure ASCII on purpose (CLAUDE.md): PowerShell 5.1 mangles a BOM-less non-ASCII script.
#
# Usage:
#   .\scripts\RenderLogbookPlaceholders.ps1 [-Browser <path to msedge.exe or chrome.exe>]
[CmdletBinding()]
param(
    [string]$Browser,
    [string]$OutDir
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $OutDir) { $OutDir = Join-Path $root 'CSVM\data\logbook' }
$work = Join-Path $root '.scratch\logbook-placeholders'
New-Item -ItemType Directory -Force $OutDir, $work | Out-Null
if (-not $Browser) {
    $Browser = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
        "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe",
        "$env:ProgramFiles\Google\Chrome\Application\chrome.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $Browser) { throw 'No Edge or Chrome found; pass -Browser.' }
}

$proto = [IO.File]::ReadAllText((Join-Path $root 'analysis\career-ui-prototype\index.html'), [Text.Encoding]::UTF8)
$utf8 = New-Object Text.UTF8Encoding($false)
$Z = 1 / 1.2
$ZLog = 0.9 / 1.2
$Ship = '${airship(''#e6eef5'')}'

# One object at an authored rectangle; its child fills the rectangle at the slot's zoom, so the
# prototype's own borders, radii and shadows scale with it.
function Put([double]$x, [double]$y, [double]$w, [double]$h, [string]$html) {
    $x = [math]::Round($x, 3); $y = [math]::Round($y, 3); $w = [math]::Round($w, 3); $h = [math]::Round($h, 3)
    "<div class=`"at`" style=`"left:${x}px;top:${y}px;width:${w}px;height:${h}px`">$html</div>"
}

function Slot([string]$name, [int]$w, [int]$h, [double[]]$body, [string[]]$frames, [hashtable]$opt = @{}) {
    $s = @{ Name = $name; W = $w; H = $h; Body = $body; Frames = $frames; Zoom = $Z; Scope = ''; Json = ''; FrameNames = $null }
    foreach ($k in $opt.Keys) { $s[$k] = $opt[$k] }
    $s
}

function Get-PngSize([string]$path) {
    # IHDR's width and height, big-endian; a byte shifted in PowerShell stays a byte, hence the casts.
    [int[]]$b = [IO.File]::ReadAllBytes($path)[16..23]
    @((($b[0] -shl 24) -bor ($b[1] -shl 16) -bor ($b[2] -shl 8) -bor $b[3]),
        (($b[4] -shl 24) -bor ($b[5] -shl 16) -bor ($b[6] -shl 8) -bor $b[7]))
}

function Invoke-Shot([string]$name, [string]$html, [int]$w, [int]$h, [int]$scale) {
    $page = Join-Path $work "$name.html"
    $png = Join-Path $work "$name.png"
    [IO.File]::WriteAllText($page, $html, $utf8)
    if (Test-Path $png) { Remove-Item $png }
    $arguments = @('--headless=new', '--disable-gpu', '--hide-scrollbars', '--no-first-run', '--no-default-browser-check',
        "--user-data-dir=`"$work\profile`"", "--force-device-scale-factor=$scale", '--default-background-color=00000000',
        '--virtual-time-budget=5000', "--window-size=$w,$h", "--screenshot=`"$png`"", ([Uri]$page).AbsoluteUri)
    # Headless Edge now and then never exits; such a run is killed and tried again.
    for ($try = 1; $try -le 3 -and -not (Test-Path $png); $try++) {
        $p = Start-Process -FilePath $Browser -ArgumentList $arguments -PassThru -WindowStyle Hidden
        if (-not $p.WaitForExit(90000)) {
            Write-Host "$name`: the browser hung, try $try"
            Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -and $_.CommandLine.Contains("$work\profile") } |
                ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        }
    }
    if (-not (Test-Path $png)) { throw "$name`: the browser wrote no screenshot" }
    $size = Get-PngSize $png
    if ($size[0] -ne $w * $scale -or $size[1] -ne $h * $scale) {
        throw "$name`: the screenshot is $($size[0])x$($size[1]), not $($w * $scale)x$($h * $scale)"
    }
    $png
}

# The zeppelin cutaway's highlight frames, in the prototype's module order (D.mods).
$Modules = @('Hangar deck', 'Machine shop', 'Crew quarters', 'Gun deck', 'Gas cells', 'Engines', 'Radio room', 'Cargo hold', 'Brig')
$highlights = for ($m = 0; $m -lt $Modules.Count; $m++) {
    "<style>.hl$m rect[data-sel=`"mod:$m`"]{display:inline;fill-opacity:1;stroke-width:4}</style>" + (Put 8 8 341 119 ("<div class=`"blue hl hl$m`">" + $Ship + '</div>'))
}

# The sortie chart's paper: a margin with the grid's letters, the neat line, the grid and a compass
# over an empty window for the sortie's map. Prototype pixels, 700.8x520.8. The blank title block is
# its own slot, a card the page lays tilted where the sheet's "title" rectangle says.
$grid = (1..6 | ForEach-Object { "<line x1=`"$($_ * 100)`" y1=`"14.4`" x2=`"$($_ * 100)`" y2=`"506.4`" stroke=`"#4d7590`" stroke-opacity=`".3`"/>" }) -join ''
$grid += (0..6 | ForEach-Object { "<text class=`"gl`" x=`"$($_ * 100 + 50)`" y=`"11`" text-anchor=`"middle`">$('ABCDEFG'[$_])</text>" }) -join ''
$grid += (1..4 | ForEach-Object { "<line x1=`"14.4`" y1=`"$($_ * 100)`" x2=`"686.4`" y2=`"$($_ * 100)`" stroke=`"#4d7590`" stroke-opacity=`".3`"/>" }) -join ''
$grid += (0..4 | ForEach-Object { "<text class=`"gl`" x=`"7`" y=`"$($_ * 100 + 54)`" text-anchor=`"middle`">$($_ + 1)</text>" }) -join ''
$sortie = '<div class="sheet"><div class="un" style="width:100%;height:100%;background:none"><svg class="sortiesvg" width="100%" height="100%" viewBox="0 0 700.8 520.8">' +
    '<path fill="#ece5c8" fill-rule="evenodd" d="M0 0H700.8V520.8H0Z M14.4 14.4V506.4H686.4V14.4Z"/>' + $grid +
    '<rect x="14.4" y="14.4" width="672" height="492" fill="none" stroke="#1e1711" stroke-width="1.5"/>' +
    '<g transform="translate(640,76)"><circle r="24" fill="none" stroke="#1e1711"/><polygon points="0,-30 6,0 0,8 -6,0" fill="#1e1711"/><text class="gl" y="-34" text-anchor="middle">N</text></g>' +
    '</svg></div></div>'
$sortieTitle = '<div style="filter:drop-shadow(0 2px 3px #0007)"><svg width="100%" height="100%" viewBox="0 0 216 68">' +
    '<rect x=".75" y=".75" width="214.5" height="66.5" fill="#ece5c8" stroke="#1e1711" stroke-width="1.5"/><rect x="4" y="4" width="208" height="60" fill="none" stroke="#1e1711" stroke-width=".7"/></svg></div>'

# The refit's blueprint paper: the grid, the neat line and the two title blocks, the weight's bar
# left empty. The plane's top view is C37's.
$bpGrid = (1..13 | ForEach-Object { "<line x1=`"$($_ * 50)`" y1=`"0`" x2=`"$($_ * 50)`" y2=`"520.8`" stroke=`"#e6eef5`" stroke-opacity=`".1`"/>" }) -join ''
$bpGrid += (1..9 | ForEach-Object { "<line x1=`"0`" y1=`"$($_ * 50)`" x2=`"700.8`" y2=`"$($_ * 50)`" stroke=`"#e6eef5`" stroke-opacity=`".1`"/>" }) -join ''
$blueprint = '<div class="sheet bp"><div class="un" style="width:100%;height:100%"><svg class="bpsvg" width="100%" height="100%" viewBox="0 0 700.8 520.8">' + $bpGrid +
    '<rect x="14" y="14" width="672.8" height="492.8" fill="none" stroke="#e6eef5" stroke-width="1.5"/>' +
    '<rect x="28" y="432" width="210" height="60" fill="#24507a" stroke="#e6eef5" stroke-width="1.5"/>' +
    '<rect x="462" y="432" width="210" height="60" fill="#24507a" stroke="#e6eef5" stroke-width="1.5"/><rect x="482" y="479" width="170" height="6" fill="none" stroke="#e6eef5"/>' +
    '</svg></div></div>'

# A closed log standing on the roster's shelf, spine out: the cover's leather with raised bands top
# and bottom and an upright label the game writes the gang's name down. The blank log for a new gang
# is paler, its label bare paper for the name box. Positions are fractions of the spine's body.
$band = { param($top) "<i style=`"position:absolute;left:0;right:0;top:$top%;height:1.5%;background:#4a220e;box-shadow:0 1px 0 #c27a44`"></i>" }
$spineBody = { param($leather, $label)
    "<div style=`"border-radius:3px;background:linear-gradient(90deg,$leather);box-shadow:inset 0 0 0 2px #4a220e,2px 3px 5px #0009`">" +
    (& $band 5) + (& $band 9.5) + (& $band 89) + (& $band 93.5) +
    "<i style=`"position:absolute;left:23.81%;top:15%;width:52.38%;height:70%;background:$label;border:1px solid #3c2d10;box-sizing:border-box;box-shadow:0 1px 2px #0008`"></i></div>" }
$spineGang = & $spineBody '#4a220e,#8a4a22 18%,#a45d2c 45%,#8a4a22 75%,#4a220e' 'linear-gradient(90deg,#a8823a,#e2c67c 50%,#a8823a)'
$spineBlank = & $spineBody '#6e4a26,#b48a5a 18%,#c9a271 45%,#b48a5a 75%,#6e4a26' '#efe6cc'

$pin = { param($fill, $on) "<div><svg class=`"mapsvg`" width=`"100%`" height=`"100%`" viewBox=`"-1.8 -1.8 15.6 15.6`"><g class=`"pin $on`"><rect width=`"12`" height=`"12`" style=`"fill:var(--$fill)`" stroke=`"#1e1711`"/></g></svg></div>" }

$slots = @(
    (Slot 'table' 1067 600 @(0, 0, 1067, 600) @(Put 0 0 1067 600 '<div class="vD"></div>'))
    (Slot 'log_board_left' 493 578 @(42, 42, 409, 494) @(Put 42 42 409 494 '<div class="half l"></div>') @{ Zoom = $ZLog; Json = '"page": [59, 58, 392, 462]' })
    (Slot 'log_board_right' 493 578 @(42, 42, 409, 494) @(Put 42 42 409 494 '<div class="half r"></div>') @{ Zoom = $ZLog; Json = '"page": [42, 58, 392, 462]' })
    (Slot 'page_left' 392 462 @(0, 0, 392, 462) @(Put 0 0 392 462 '<div class="pg l"></div>') @{ Zoom = $ZLog })
    (Slot 'page_right' 392 462 @(0, 0, 392, 462) @(Put 0 0 392 462 '<div class="pg r"></div>') @{ Zoom = $ZLog })
    (Slot 'cover' 173 211 @(24, 24, 125, 163) @(Put 24 24 125 163 '<div class="closed"><span class="lbl" style="width:115.2px;height:45.6px"></span></div>') @{ Json = '"label": [38.5, 86.5, 96, 38]' })
    (Slot 'spine' 100 416 @(8, 6, 84, 400) @((Put 8 6 84 400 $spineGang), (Put 8 6 84 400 $spineBlank)) @{ FrameNames = @('gang', 'blank'); Json = '"label": [28, 66, 44, 280]' })
    (Slot 'leaf' 420 490 @(14, 14, 392, 462) @(Put 14 14 392 462 '<div class="leaf" style="opacity:1"></div>') @{ Zoom = $ZLog })
    (Slot 'rail' 1067 49 @(0, 0, 1067, 47) @(Put 0 0 1067 46.667 '<div class="rail"><div class="id"></div><div class="tabs"></div><div class="cash"></div></div>') @{ Scope = 'vA'; Json = '"gang": [0, 0, 142, 47], "tabs": [142, 0, 747, 47], "cash": [889, 0, 178, 47]' })
    (Slot 'tab_plate' 71 38 @(0, 0, 71, 38) @((Put 0 0 71 38 '<span class="tab"></span>'), (Put 0 0 71 38 '<span class="tab on"></span>')) @{ Scope = 'vA'; FrameNames = @('off', 'on') })
    (Slot 'note' 206 166 @(8, 8, 190, 150) @(Put 8 8 190 150 '<div class="paste"></div>'))
    (Slot 'telegram' 213 108 @(8, 8, 197, 92) @(Put 8 8 197 92 '<div class="paste tele"></div>'))
    # The tag bare of its eyelet and its curl of string: the page pins its corner and draws the thread to what it labels.
    (Slot 'string_tag' 235 157 @(20, 20, 195, 117) @(Put 20 20 195 117 '<style>.tag::before,.tag::after{display:none}</style><div class="tag"></div>'))
    (Slot 'plaque' 130 36 @(4, 4, 122, 28) @(Put 4 4 122 28 '<span class="pl"></span>'))
    (Slot 'watch_case' 112 144 @(14.333, 44.333, 83.333, 83.333) @(Put 14.333 44.333 83.333 83.333 '<div class="watch"><u></u></div>') @{ Json = '"pivot": [56, 86], "face": [21, 51, 70, 70]' })
    (Slot 'watch_face' 70 70 @(0, 0, 70, 70) @(Put -6.667 -6.667 83.333 83.333 '<div class="watch bare"><span class="face"><em class="n0">100</em><em class="n25">25</em><em class="n50">50</em><em class="n75">75</em></span></div>') @{ Json = '"pivot": [35, 35]' })
    (Slot 'watch_hand' 4 38 @(1.167, 0.833, 1.667, 36.667) @(Put -39.667 -11.667 83.333 83.333 '<div class="watch bare"><i></i></div>') @{ Json = '"pivot": [2, 30]' })
    (Slot 'port_pin' 13 13 @(0, 0, 13, 13) @((Put 0 0 13 13 (& $pin 'red' '')), (Put 0 0 13 13 (& $pin 'blue' '')), (Put 0 0 13 13 (& $pin 'red' 'on')), (Put 0 0 13 13 (& $pin 'blue' 'on'))) @{ FrameNames = @('away', 'here', 'away picked', 'here picked'); Json = '"pivot": [6.5, 6.5]' })
    (Slot 'sortie_sheet' 616 466 @(16, 16, 584, 434) @(Put 16 16 584 434 $sortie) @{ Json = '"window": [28, 28, 560, 410], "title": [39.3, 369.3, 180, 56.7]' })
    (Slot 'sortie_title' 192 69 @(6, 6, 180, 56.7) @(Put 6 6 180 56.667 $sortieTitle))
    (Slot 'sortie_roll'47 469 @(11, 11, 25, 447) @(Put 11 11 25 447 '<div class="sheet" style="filter:none"><div class="roll" style="left:0;top:3px;bottom:3px;width:100%;height:auto"></div></div>') @{ Json = '"onSheet": [570, -6.7]' })
    (Slot 'pin_objective' 38 38 @(8, 8, 22, 22) @(Put 8 8 22 22 '<span class="pinh" style="--c:#2c4a6e"></span>') @{ Json = '"pivot": [19, 19]' })
    (Slot 'pin_threat' 38 38 @(8, 8, 22, 22) @(Put 8 8 22 22 '<span class="pinh" style="--c:#a52c20"></span>') @{ Json = '"pivot": [19, 19]' })
    (Slot 'stamp_met' 52 24 @(0, 0, 52, 24) @(Put 0 0 52 24 '<span class="stamp ok" style="display:grid;place-items:center;padding:0">Met</span>'))
    (Slot 'stamp_missed' 76 24 @(0, 0, 76, 24) @(Put 0 0 76 24 '<span class="stamp" style="display:grid;place-items:center;padding:0">Missed</span>'))
    (Slot 'orders_slip' 408 483 @(8, 8, 392, 467) @(Put 8 8 392 467 '<div class="paste orders"></div>'))
    (Slot 'clipboard' 443 517 @(20, 20, 403, 477) @(Put 20 20 403 477 '<div class="board noclip"></div>') @{ Json = '"sheet": [30, 45, 383.3, 441.7], "clip": [167.3, 11.7, 108.3, 38.3]' })
    (Slot 'clipboard_clip' 120 50 @(6, 6, 108.3, 38.3) @(Put -141.5 14.333 403 50 '<div class="board cliponly"></div>'))
    (Slot 'sheet_blank' 392 450 @(4, 4, 383.3, 441.7) @(Put 4 4 383.333 441.667 '<div class="form"></div>'))
    (Slot 'sheet_chit' 392 450 @(4, 4, 383.3, 441.7) @(Put 4 4 383.333 441.667 '<div class="form chit"></div>'))
    (Slot 'blueprint' 616 466 @(16, 16, 584, 434) @(Put 16 16 584 434 $blueprint) @{ Json = '"titles": [[39.3, 376, 175, 50], [401, 376, 175, 50]], "weightBar": [417.7, 415.2, 141.7, 5]' })
    (Slot 'slot_pin' 40 40 @(9, 9, 22, 22) @((Put 9 9 22 22 '<span class="pinh"></span>'), (Put 9 9 22 22 '<span class="pinh on"></span>')) @{ Scope = 'bp'; FrameNames = @('off', 'on'); Json = '"pivot": [20, 20]' })
    (Slot 'swatch_frame' 37 28 @(0, 0, 37, 28) @(Put 0 0 37 28 '<span class="sw" style="background:none"></span>'))
    (Slot 'zeppelin_cutaway' 357 135 @(8, 8, 341, 119) @(Put 8 8 341 119 ('<div class="blue">' + $Ship + '</div>')) @{ Zoom = $ZLog; Json = '"ship": [15.5, 15.5, 326, 104]' })
    (Slot 'zeppelin_highlight' 357 135 @(8, 8, 341, 119) $highlights @{ Zoom = $ZLog; FrameNames = $Modules; Json = '"ship": [15.5, 15.5, 326, 104]' })
)

$json = New-Object Collections.Generic.List[string]
foreach ($s in $slots) {
    $n = $s.Frames.Count
    $css = "html,body{margin:0;width:100%;height:100%;background:transparent!important;overflow:hidden}" +
        "*,*::before,*::after{animation:none!important;transition:none!important}" +
        ".slotframe{position:absolute;top:0;overflow:hidden}.at{position:absolute}" +
        ".at>*{position:absolute!important;inset:0!important;width:auto!important;height:auto!important;min-width:0!important;min-height:0!important;margin:0!important;transform:none!important;rotate:none!important;translate:none!important;zoom:$([math]::Round($s.Zoom, 7))}" +
        ".bare,.cliponly,.hl{background:none!important;box-shadow:none!important}.bare::before,.bare::after,.noclip::before{display:none!important}" +
        ".hl svg>polygon,.hl svg>ellipse,.hl svg>rect,.hl rect[data-sel]{display:none}"
    # A frame's class must be one the prototype does not style: its .vD .cell (the roster's cells)
    # has a translucent white fill and border that would cover the transparent ground.
    $cells = for ($i = 0; $i -lt $n; $i++) {
        "<div class=`"slotframe $($s.Scope)`" style=`"left:$($i * $s.W)px;width:$($s.W)px;height:$($s.H)px`">$($s.Frames[$i])</div>"
    }
    $markup = '<div class="stage" style="left:0;top:0;width:100%;height:100%;overflow:visible"><div class="vD" style="background:none"><div class="vB" style="background:none">' + ($cells -join '') + '</div></div></div>'
    # The prototype runs first and draws its own screen; this then replaces the body with the slot,
    # with the prototype's functions (airship) and data still in scope. The style goes in with it:
    # a style after the prototype's markup is in the body the replacement clears.
    $html = "<!doctype html><meta charset=`"utf-8`">$proto<script>S.sel.mod=-1;document.body.innerHTML=``<style>$css</style>$markup``;</script>"
    $png = Invoke-Shot $s.Name $html ($s.W * $n) $s.H 2
    Copy-Item $png (Join-Path $OutDir "$($s.Name).png.bin") -Force
    # Invariant digits: -join formats a double by the current culture, a comma under German.
    $body = ($s.Body | ForEach-Object { ([math]::Round($_, 1)).ToString([Globalization.CultureInfo]::InvariantCulture) }) -join ', '
    $line = "    { `"name`": `"$($s.Name)`", `"file`": `"$($s.Name).png.bin`", `"width`": $($s.W), `"height`": $($s.H), `"frames`": $n, `"body`": [$body]"
    if ($s.FrameNames) { $line += ', "frameNames": [' + (($s.FrameNames | ForEach-Object { "`"$_`"" }) -join ', ') + ']' }
    if ($s.Json) { $line += ", $($s.Json)" }
    $json.Add($line + ' }')
    Write-Host ("{0,-20} {1}x{2} x{3}  {4:N0} bytes" -f $s.Name, $s.W, $s.H, $n, (Get-Item (Join-Path $OutDir "$($s.Name).png.bin")).Length)
}

$about = 'PLAN-career-logbook B11: placeholder art rendered from analysis/career-ui-prototype/index.html by scripts/RenderLogbookPlaceholders.ps1, replaced slot for slot by E51. ' +
    'width and height are one frame in authored pixels; a file is scale times width times frames wide and scale times height tall, its frames left to right. ' +
    'body is the object itself inside a frame (outside it is margin and shadow); the other rectangles are [x, y, width, height] and points [x, y] in the same frame.'
$text = "{`n  `"about`": `"$about`",`n  `"scale`": 2,`n  `"slots`": [`n" + ($json -join ",`n") + "`n  ]`n}`n"
[IO.File]::WriteAllText((Join-Path $OutDir 'slots.json'), $text, $utf8)

# The contact sheet: every slot at its authored size on a checker, so the alpha shows.
$x = 16; $y = 16; $rowH = 0; $maxW = 1900; $items = @()
foreach ($s in $slots) {
    # A strip wider than the sheet is shown smaller; the label says so.
    $fit = [math]::Min(1.0, ($maxW - 32) / ($s.W * $s.Frames.Count))
    $w = [math]::Floor($s.W * $s.Frames.Count * $fit); $h = [math]::Floor($s.H * $fit)
    if ($x + $w + 16 -gt $maxW) { $x = 16; $y += $rowH + 36; $rowH = 0 }
    $items += "<div style=`"position:absolute;left:${x}px;top:${y}px`"><div class=`"l`">$($s.Name) $($s.W)x$($s.H)$(if ($s.Frames.Count -gt 1) { ' x' + $s.Frames.Count })$(if ($fit -lt 1) { ', shown smaller' })</div><img src=`"$($s.Name).png`" width=`"$w`" height=`"$h`"></div>"
    $x += [math]::Max($w, 150) + 16
    $rowH = [math]::Max($rowH, $h)
}
$sheetH = $y + $rowH + 52
$contact = "<!doctype html><meta charset=`"utf-8`"><style>body{margin:0;background:repeating-conic-gradient(#8c8c8c 0 25%,#b4b4b4 0 50%) 0 0/16px 16px;font:12px/16px sans-serif}" +
    ".l{background:#000c;color:#fff;padding:0 4px;display:inline-block;margin-bottom:2px}img{display:block}</style>" + ($items -join '')
$sheet = Invoke-Shot 'contact' $contact $maxW $sheetH 1
Write-Host "contact sheet: $sheet"
$total = ($slots | ForEach-Object { (Get-Item (Join-Path $OutDir "$($_.Name).png.bin")).Length } | Measure-Object -Sum).Sum
Write-Host ("{0} slots, {1:N0} bytes in {2}" -f $slots.Count, $total, $OutDir)
