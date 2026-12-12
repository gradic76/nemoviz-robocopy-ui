<# : batch launcher; PowerShell sees this block as a comment
@echo off
start "" powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -Command "& ([scriptblock]::Create([IO.File]::ReadAllText('%~f0', [Text.Encoding]::UTF8))) %*"
goto :eof
#>
# Simple accessible front end for robocopy.
# Pick source (A) and destination (B), set switches, run, get a plain-language summary.
# Run with -SelfTest to copy a small temp tree without showing the window.
param([switch]$SelfTest)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

$script:proc = $null
$script:logPath = $null
$script:stopped = $false
$script:dryRun = $false
$script:tab = 0
$script:row = -1

$modes = @(
    @{ T = 'Kopiraj s podmapama, i praznima (/E)'; A = '/E' },
    @{ T = 'Kopiraj samo glavnu mapu, bez podmapa'; A = '' },
    @{ T = 'Zrcali: kopiraj i obriši višak na odredištu (/MIR)'; A = '/MIR'; D = 'mir' },
    @{ T = 'Premjesti: kopiraj s podmapama pa obriši izvor (/E /MOVE)'; A = '/E /MOVE'; D = 'move' }
)
$copies = @(
    @{ T = 'Sadržaj, atribute i vremena (/COPY:DAT)'; A = '/COPY:DAT' },
    @{ T = 'Uz to i dozvole (/COPY:DATS)'; A = '/COPY:DATS' },
    @{ T = 'Uz to dozvole i vlasnika, traži administratora (/COPY:DATSO)'; A = '/COPY:DATSO' }
)

# ---------- layout helpers ----------

$form = New-Object System.Windows.Forms.Form
$form.Text = 'Robocopy'
$form.StartPosition = 'CenterScreen'
$form.FormBorderStyle = 'FixedDialog'
$form.MaximizeBox = $false
$form.AutoScaleDimensions = New-Object System.Drawing.SizeF(96, 96)
$form.AutoScaleMode = 'Dpi'
$form.AutoSize = $true
$form.AutoSizeMode = 'GrowAndShrink'

$t = New-Object System.Windows.Forms.TableLayoutPanel
$t.ColumnCount = 3
[void]$t.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle('AutoSize')))
[void]$t.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle('AutoSize')))
[void]$t.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle('AutoSize')))
$t.AutoSize = $true
$t.AutoSizeMode = 'GrowAndShrink'
$t.Padding = New-Object System.Windows.Forms.Padding(10)
$t.Location = New-Object System.Drawing.Point(0, 0)
$form.Controls.Add($t)

function Add-Row {
    $script:row = $t.RowCount
    $t.RowCount = $t.RowCount + 1
    [void]$t.RowStyles.Add((New-Object System.Windows.Forms.RowStyle('AutoSize')))
}

function Put($ctl, [int]$col, [int]$span = 1) {
    $ctl.TabIndex = $script:tab
    $script:tab++
    $t.Controls.Add($ctl, $col, $script:row)
    if ($span -gt 1) { $t.SetColumnSpan($ctl, $span) }
}

function New-Label([string]$text) {
    $l = New-Object System.Windows.Forms.Label
    $l.Text = $text
    $l.AutoSize = $true
    $l.Anchor = 'Left'
    $l.Margin = New-Object System.Windows.Forms.Padding(3, 6, 8, 3)
    $l
}

function Add-PathRow([string]$labelText, [string]$name, [string]$buttonText, [string]$dialogText) {
    Add-Row
    Put (New-Label $labelText) 0
    $tb = New-Object System.Windows.Forms.TextBox
    $tb.Width = 420
    $tb.AccessibleName = $name
    Put $tb 1
    $b = New-Object System.Windows.Forms.Button
    $b.Text = $buttonText
    $b.AutoSize = $true
    $b.Tag = @{ Box = $tb; Text = $dialogText }
    $b.Add_Click({
        $d = New-Object System.Windows.Forms.FolderBrowserDialog
        $d.Description = $this.Tag.Text
        $cur = $this.Tag.Box.Text.Trim().Trim('"')
        if ($cur -and (Test-Path -LiteralPath $cur -PathType Container)) { $d.SelectedPath = $cur }
        if ($d.ShowDialog($form) -eq 'OK') { $this.Tag.Box.Text = $d.SelectedPath }
    })
    Put $b 2
    $tb
}

function Add-ComboRow([string]$labelText, [string]$name, $items, [int]$default) {
    Add-Row
    Put (New-Label $labelText) 0
    $c = New-Object System.Windows.Forms.ComboBox
    $c.DropDownStyle = 'DropDownList'
    $c.Width = 420
    $c.AccessibleName = $name
    foreach ($i in $items) { [void]$c.Items.Add($i) }
    $c.SelectedIndex = $default
    Put $c 1 2
    $c
}

function Add-Check([string]$text, [bool]$checked) {
    Add-Row
    $c = New-Object System.Windows.Forms.CheckBox
    $c.Text = $text
    $c.AutoSize = $true
    $c.Checked = $checked
    Put $c 0 3
    $c
}

function Add-TextRow([string]$labelText, [string]$name) {
    Add-Row
    Put (New-Label $labelText) 0
    $tb = New-Object System.Windows.Forms.TextBox
    $tb.Width = 420
    $tb.AccessibleName = $name
    Put $tb 1 2
    $tb
}

# ---------- controls ----------

$tbSrc = Add-PathRow '&A, izvor:' 'Izvor' 'Odaberi i&zvor...' 'Odaberi izvornu mapu'
$tbDst = Add-PathRow '&B, odredište:' 'Odredište' 'Odaberi o&dredište...' 'Odaberi odredišnu mapu'

$cbMode    = Add-ComboRow 'Način:' 'Način' ($modes | ForEach-Object { $_.T }) 0
$cbCopy    = Add-ComboRow 'Što kopirati:' 'Što kopirati' ($copies | ForEach-Object { $_.T }) 0
$cbRetry   = Add-ComboRow 'Broj ponavljanja (/R):' 'Broj ponavljanja' @('0', '1', '2', '3', '5', '10') 2
$cbWait    = Add-ComboRow 'Pauza (/W):' 'Pauza' @('1 s', '5 s', '10 s', '30 s') 1
$cbThreads = Add-ComboRow 'Broj niti (/MT):' 'Broj niti' @('Jedna', '4', '8', '16', '32') 2

$chkDry = Add-Check 'Suha proba: samo pokaži što bi se dogodilo (/L)' $false
$chkZ   = Add-Check 'Nastavljivo kopiranje velikih datoteka (/Z)' $false
$chkXO  = Add-Check 'Preskoči datoteke koje su na odredištu novije (/XO)' $false
$chkXJ  = Add-Check 'Preskoči poveznice na druge mape (/XJ)' $true
$chkXA  = Add-Check 'Izostavi skrivene i sistemske datoteke (/XA:SH)' $false
$chkLog = Add-Check 'Spremi zapisnik u Dokumenti\Robocopy' $true

$tbXD = Add-TextRow 'Izostavi mape (/XD), odvoji s ;' 'Izostavi mape'
$tbXF = Add-TextRow 'Izostavi datoteke (/XF), odvoji s ;' 'Izostavi datoteke'

Add-Row
Put (New-Label 'Naredba:') 0
$tbCmd = New-Object System.Windows.Forms.TextBox
$tbCmd.Multiline = $true
$tbCmd.ReadOnly = $true
$tbCmd.WordWrap = $true
$tbCmd.ScrollBars = 'Vertical'
$tbCmd.Width = 420
$tbCmd.Height = 70
$tbCmd.AccessibleName = 'Naredba'
Put $tbCmd 1 2

Add-Row
$lbStatus = New-Object System.Windows.Forms.Label
$lbStatus.AutoSize = $true
$lbStatus.Text = 'Stanje: spremno.'
$lbStatus.Margin = New-Object System.Windows.Forms.Padding(3, 8, 3, 3)
Put $lbStatus 0 3

Add-Row
$flow = New-Object System.Windows.Forms.FlowLayoutPanel
$flow.FlowDirection = 'RightToLeft'
$flow.AutoSize = $true
$flow.Anchor = 'Right'
$btnOk = New-Object System.Windows.Forms.Button
$btnOk.Text = '&Potvrdi'
$btnOk.AutoSize = $true
$btnCancel = New-Object System.Windows.Forms.Button
$btnCancel.Text = 'Odustani'
$btnCancel.AutoSize = $true
$btnHelp = New-Object System.Windows.Forms.Button
$btnHelp.Text = 'Po&moć'
$btnHelp.AutoSize = $true
$flow.Controls.Add($btnHelp)
$flow.Controls.Add($btnCancel)
$flow.Controls.Add($btnOk)
$btnOk.TabIndex = 0
$btnCancel.TabIndex = 1
$btnHelp.TabIndex = 2
Put $flow 0 3

$form.CancelButton = $btnCancel
$btnCancel.DialogResult = 'None'

# ---------- command building ----------

function Quote-Path([string]$p) {
    $p = $p.Trim().Trim('"')
    if ($p.EndsWith('\')) { $p += '.' }
    '"' + $p + '"'
}

function Quote-Item([string]$p) {
    '"' + $p.Trim().Trim('"').TrimEnd('\') + '"'
}

function Split-List([string]$s) {
    @($s -split ';' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

function Get-ArgList {
    $a = New-Object System.Collections.Generic.List[string]
    $a.Add((Quote-Path $tbSrc.Text))
    $a.Add((Quote-Path $tbDst.Text))
    $m = $modes[$cbMode.SelectedIndex].A
    if ($m) { foreach ($s in ($m -split ' ')) { $a.Add($s) } }
    $a.Add($copies[$cbCopy.SelectedIndex].A)
    $a.Add('/DCOPY:DAT')
    $a.Add('/R:' + $cbRetry.SelectedItem)
    $a.Add('/W:' + ($cbWait.SelectedItem -replace '\D', ''))
    if ($cbThreads.SelectedIndex -gt 0) { $a.Add('/MT:' + $cbThreads.SelectedItem) }
    if ($chkDry.Checked) { $a.Add('/L') }
    if ($chkZ.Checked) { $a.Add('/Z') }
    if ($chkXO.Checked) { $a.Add('/XO') }
    if ($chkXJ.Checked) { $a.Add('/XJ') }
    if ($chkXA.Checked) { $a.Add('/XA:SH') }
    $xd = Split-List $tbXD.Text
    if ($xd.Count) { $a.Add('/XD'); foreach ($i in $xd) { $a.Add((Quote-Item $i)) } }
    $xf = Split-List $tbXF.Text
    if ($xf.Count) { $a.Add('/XF'); foreach ($i in $xf) { $a.Add((Quote-Item $i)) } }
    $a.Add('/NP')
    , $a
}

function Update-Preview {
    $tbCmd.Text = 'robocopy ' + ((Get-ArgList) -join ' ') + ' /UNILOG:<zapisnik>'
}

foreach ($c in @($tbSrc, $tbDst, $tbXD, $tbXF)) { $c.Add_TextChanged({ Update-Preview }) }
foreach ($c in @($cbMode, $cbCopy, $cbRetry, $cbWait, $cbThreads)) { $c.Add_SelectedIndexChanged({ Update-Preview }) }
foreach ($c in @($chkDry, $chkZ, $chkXO, $chkXJ, $chkXA)) { $c.Add_CheckedChanged({ Update-Preview }) }
Update-Preview

# ---------- running ----------

function Show-Msg([string]$text, [string]$buttons = 'OK', [string]$icon = 'Information', [string]$def = 'Button1') {
    [System.Windows.Forms.MessageBox]::Show($form, $text, 'Robocopy', $buttons, $icon, $def)
}

function Test-Input {
    $src = $tbSrc.Text.Trim().Trim('"')
    $dst = $tbDst.Text.Trim().Trim('"')
    if (-not $src -or -not (Test-Path -LiteralPath $src -PathType Container)) {
        Show-Msg 'Izvorna mapa ne postoji.' 'OK' 'Warning' | Out-Null
        $tbSrc.Focus() | Out-Null
        return $false
    }
    if (-not $dst) {
        Show-Msg 'Upiši ili odaberi odredište.' 'OK' 'Warning' | Out-Null
        $tbDst.Focus() | Out-Null
        return $false
    }
    $fs = [IO.Path]::GetFullPath($src).TrimEnd('\')
    $fd = [IO.Path]::GetFullPath($dst).TrimEnd('\')
    if ($fs -ieq $fd) {
        Show-Msg 'Izvor i odredište su ista mapa.' 'OK' 'Warning' | Out-Null
        return $false
    }
    if ($fd.StartsWith($fs + '\', [StringComparison]::OrdinalIgnoreCase)) {
        Show-Msg 'Odredište ne smije biti unutar izvora.' 'OK' 'Warning' | Out-Null
        return $false
    }
    if (-not $chkDry.Checked) {
        $d = $modes[$cbMode.SelectedIndex].D
        $q = $null
        if ($d -eq 'mir') { $q = "Zrcaljenje briše na odredištu sve čega nema u izvoru:`n$fd`n`nNastaviti?" }
        if ($d -eq 'move') { $q = "Premještanje briše datoteke iz izvora nakon kopiranja:`n$fs`n`nNastaviti?" }
        if ($q -and (Show-Msg $q 'YesNo' 'Warning' 'Button2') -ne 'Yes') { return $false }
    }
    $true
}

function Set-Title([string]$state) {
    if ($state) { $form.Text = 'Robocopy – ' + $state } else { $form.Text = 'Robocopy' }
}

function Start-Robo([string]$extra, [string]$log) {
    $list = Get-ArgList
    if ($extra) { $list.Add($extra) }
    $list.Add('/UNILOG:"' + $log + '"')
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = Join-Path $env:SystemRoot 'System32\robocopy.exe'
    $psi.Arguments = $list -join ' '
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    [System.Diagnostics.Process]::Start($psi)
}

# Phase 1 (count): a quiet /L run that tells how many files will be copied.
# Phase 2 (copy): the real run; progress = copied file lines in its log / count.
# A dry run requested by the user skips phase 1.
function Start-Copy {
    $logDir = $env:TEMP
    if ($chkLog.Checked) { $logDir = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Robocopy' }
    New-Item -ItemType Directory -Force -Path $logDir | Out-Null
    $script:logPath = Join-Path $logDir ('robocopy-' + (Get-Date -Format 'yyyy-MM-dd-HHmmss') + '.log')
    $script:stopped = $false
    $script:dryRun = $chkDry.Checked
    $script:total = 0
    $script:done = 0
    $script:readPos = 0
    $script:partial = ''
    if ($script:dryRun) {
        Start-Phase2
    }
    else {
        $script:phase = 'count'
        $script:countLog = Join-Path $env:TEMP ('robocopy-count-' + [Guid]::NewGuid().ToString('N') + '.log')
        Set-Title 'Brojanje'
        $script:proc = Start-Robo '/L' $script:countLog
    }
}

function Start-Phase2 {
    $script:phase = 'copy'
    if ($script:dryRun) { Set-Title 'Suha proba' } else { Set-Title 'Kopiranje 0%' }
    $script:proc = Start-Robo '' $script:logPath
}

function End-Count {
    $f = Get-FileCounts $script:countLog
    if ($f) { $script:total = $f[1] }
    Remove-Item -LiteralPath $script:countLog -Force -ErrorAction SilentlyContinue
}

$fileLineRx = '^\s*(New File|Newer|Older|Changed|Tweaked)\s'

# Reads only the part of the growing UTF-16 log added since the last call.
function Read-Progress {
    try { $fs = [IO.File]::Open($script:logPath, 'Open', 'Read', 'ReadWrite') } catch { return }
    try {
        $n = $fs.Length - $script:readPos
        if ($n -lt 2) { return }
        $n = [int][Math]::Min($n, 8MB)
        $n -= $n % 2
        $buf = New-Object byte[] $n
        $fs.Position = $script:readPos
        $r = $fs.Read($buf, 0, $n)
        $r -= $r % 2
        $script:readPos += $r
        $lines = ($script:partial + [Text.Encoding]::Unicode.GetString($buf, 0, $r)) -split "`n"
        $script:partial = $lines[-1]
        if ($lines.Count -gt 1) {
            foreach ($l in $lines[0..($lines.Count - 2)]) { if ($l -match $fileLineRx) { $script:done++ } }
        }
    }
    finally { $fs.Close() }
}

function Get-Percent {
    if ($script:total -le 0) { return 0 }
    [int][Math]::Min(99, [Math]::Floor(100 * $script:done / $script:total))
}

function Get-FileCounts([string]$path, [string]$kind = 'Files') {
    $res = $null
    if ($path -and (Test-Path -LiteralPath $path)) {
        foreach ($l in (Get-Content -LiteralPath $path -Encoding Unicode)) {
            if ($l -match ('^\s*' + $kind + '\s*:\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s+(\d+)')) {
                $res = 1..6 | ForEach-Object { [long]$Matches[$_] }
            }
        }
    }
    $res
}

function Get-Summary([int]$code) {
    $files = Get-FileCounts $script:logPath 'Files'
    $dirs = Get-FileCounts $script:logPath 'Dirs'
    $s = New-Object System.Collections.Generic.List[string]
    if ($script:stopped) { $s.Add('Kopiranje je zaustavljeno.') }
    elseif ($script:dryRun) { $s.Add('Suha proba je gotova, ništa nije promijenjeno. Brojevi pokazuju što bi se dogodilo.') }
    else { $s.Add('Kopiranje je gotovo.') }
    if (-not $script:stopped) {
        if ($files) { $s.Add("Datoteke: ukupno $($files[0]), kopirano $($files[1]), preskočeno $($files[2]), neuspjelo $($files[4]), višak na odredištu $($files[5]).") }
        if ($dirs) { $s.Add("Mape: ukupno $($dirs[0]), kopirano $($dirs[1]), neuspjelo $($dirs[4]).") }
        if ($code -ge 16) { $s.Add('Ozbiljna greška: Robocopy nije mogao raditi, vjerojatno zbog putanje ili dozvola.') }
        elseif ($code -band 8) { $s.Add('Neke datoteke ili mape nisu kopirane.') }
        elseif ($code -band 4) { $s.Add('Neke datoteke ili mape se ne podudaraju.') }
        else { $s.Add('Bez grešaka.') }
        $s.Add("Izlazni kod: $code.")
    }
    $s -join "`n"
}

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 500
$timer.Add_Tick({
    if (-not $script:proc) { return }
    if ($script:phase -eq 'copy' -and -not $script:dryRun) {
        Read-Progress
        Set-Title ('Kopiranje ' + (Get-Percent) + '%')
    }
    if (-not $script:proc.HasExited) { return }
    $code = $script:proc.ExitCode
    $script:proc = $null
    if ($script:phase -eq 'count' -and -not $script:stopped) {
        End-Count
        try { Start-Phase2 }
        catch { $script:stopped = $true }
        if ($script:proc) { return }
    }
    $timer.Stop()
    $btnCancel.Text = 'Odustani'
    $lbStatus.Text = 'Stanje: završeno.'
    Set-Title ''
    if ($script:phase -eq 'count') {
        Remove-Item -LiteralPath $script:countLog -Force -ErrorAction SilentlyContinue
        Show-Msg 'Kopiranje je zaustavljeno prije početka.' | Out-Null
        return
    }
    if ($true) {
        $text = (Get-Summary $code) + "`n`nOtvoriti zapisnik?"
        $icon = 'Information'
        if ($code -ge 8 -and -not $script:stopped) { $icon = 'Warning' }
        if ((Show-Msg $text 'YesNo' $icon 'Button2') -eq 'Yes') {
            Start-Process notepad.exe -ArgumentList ('"' + $script:logPath + '"')
        }
    }
})

function Test-Running { $script:proc -and -not $script:proc.HasExited }

function Confirm-Stop {
    if ((Show-Msg 'Zaustaviti kopiranje? Datoteka koja se upravo kopira ostat će nedovršena.' 'YesNo' 'Question' 'Button2') -eq 'Yes') {
        $script:stopped = $true
        try { $script:proc.Kill() } catch { }
        return $true
    }
    $false
}

$btnOk.Add_Click({
    if (Test-Running) { Show-Msg 'Kopiranje je već u tijeku.' | Out-Null; return }
    if (-not (Test-Input)) { return }
    try {
        Start-Copy
        $btnCancel.Text = 'Zaustavi'
        $lbStatus.Text = 'Stanje: kopiranje u tijeku.'
        $timer.Start()
    }
    catch {
        Show-Msg ('Robocopy se nije pokrenuo: ' + $_.Exception.Message) 'OK' 'Error' | Out-Null
    }
})

$helpText = @'
Robocopy, pomoć

F1 otvara ovu pomoć, Esc je zatvara.

A, izvor: mapa iz koje se kopira.
B, odredište: mapa u koju se kopira. Ako ne postoji, bit će stvorena.

Način:
- Kopiraj s podmapama: cijelo stablo mapa, i prazne mape. Na odredištu se ništa ne briše.
- Kopiraj samo glavnu mapu: samo datoteke iz izvora, bez podmapa.
- Zrcali: odredište postaje točna kopija izvora. Što na odredištu nema u izvoru, briše se.
- Premjesti: kopira cijelo stablo, a zatim briše izvor.

Što kopirati: uz sadržaj se uvijek prenose atributi i vremena izmjene. Dozvole su korisne pri selidbi unutar istog računala. Vlasnika može postaviti samo administrator.

Broj ponavljanja: koliko puta ponovno pokušati kad datoteka ne uspije, na primjer jer je zaključana.
Pauza: koliko čekati između pokušaja.
Broj niti: koliko datoteka kopirati istodobno. Ubrzava kopiranje mnogo malih datoteka, a kod nekoliko velikih nema razlike.

Suha proba: ništa ne kopira ni briše, samo javi što bi napravio. Dobro je prije zrcaljenja.
Nastavljivo kopiranje velikih datoteka: ako se kopiranje prekine usred velike datoteke, nastavlja od mjesta prekida. Malo je sporije, pa je korisno uglavnom preko mreže.
Preskoči novije na odredištu: ne prepisuje datoteku ako je ona na odredištu novija nego u izvoru.
Preskoči poveznice na druge mape: neke mape su samo poveznice na drugo mjesto, na primjer stare mape u korisničkom profilu. Bez ove kvačice Robocopy bi ih kopirao kao prave mape, ponekad i u beskonačnoj petlji. Ostavi uključeno.
Izostavi skrivene i sistemske: preskače datoteke s tim atributima, na primjer desktop.ini i Thumbs.db.
Spremi zapisnik: zapisnik ide u Dokumenti\Robocopy, s datumom i vremenom u imenu. Bez kvačice ide u privremenu mapu Windowsa.

Izostavi mape: imena mapa ili pune putanje, odvojene točkom-zarezom. Samo ime izostavlja svaku mapu tog imena, na bilo kojoj dubini. Primjer: node_modules; .git; D:\Izvor\Stari
Izostavi datoteke: imena datoteka ili zamjenski znakovi, odvojeni točkom-zarezom. Primjer: *.tmp; *.bak; Thumbs.db
Zamjenski znakovi * i ? rade i za mape.

Naredba: naredba koja će se pokrenuti, za provjeru. Može se kopirati.
Potvrdi: pokreće kopiranje. Zrcaljenje i premještanje prije toga traže potvrdu.
Odustani: zatvara prozor. Dok kopiranje traje, zove se Zaustavi i prekida ga.
Na kraju se javlja sažetak, uz ponudu da se otvori zapisnik.
'@

function Show-Help {
    $h = New-Object System.Windows.Forms.Form
    $h.Text = 'Robocopy, pomoć'
    $h.StartPosition = 'CenterParent'
    $h.AutoScaleDimensions = New-Object System.Drawing.SizeF(96, 96)
    $h.AutoScaleMode = 'Dpi'
    $h.ClientSize = New-Object System.Drawing.Size(600, 520)
    $h.MinimizeBox = $false
    $h.MaximizeBox = $false
    $tb = New-Object System.Windows.Forms.TextBox
    $tb.Multiline = $true
    $tb.ReadOnly = $true
    $tb.WordWrap = $true
    $tb.ScrollBars = 'Vertical'
    $tb.Dock = 'Fill'
    $tb.AccessibleName = 'Pomoć'
    $tb.Text = $helpText -replace "`r?`n", "`r`n"
    $b = New-Object System.Windows.Forms.Button
    $b.Text = 'Zatvori'
    $b.Dock = 'Bottom'
    $b.Height = 32
    $b.DialogResult = 'Cancel'
    $h.Controls.Add($tb)
    $h.Controls.Add($b)
    $tb.TabIndex = 0
    $b.TabIndex = 1
    $h.CancelButton = $b
    $h.Add_Shown({ $tb.Focus() | Out-Null; $tb.Select(0, 0) })
    [void]$h.ShowDialog($form)
    $h.Dispose()
}

$btnHelp.Add_Click({ Show-Help })
$form.KeyPreview = $true
$form.Add_KeyDown({
    if ($_.KeyCode -eq 'F1') { $_.Handled = $true; Show-Help }
})

$btnCancel.Add_Click({
    if (Test-Running) { [void](Confirm-Stop); return }
    $form.Close()
})

$form.Add_FormClosing({
    if (Test-Running) {
        if (-not (Confirm-Stop)) { $_.Cancel = $true }
    }
})

# ---------- self test or show ----------

if ($SelfTest) {
    $root = Join-Path $env:TEMP ('robogui-test-' + [Guid]::NewGuid().ToString('N'))
    $src = Join-Path $root 'izvor šđčćž'
    $dst = Join-Path $root 'odredište'
    New-Item -ItemType Directory -Force -Path (Join-Path $src 'podmapa') | Out-Null
    'a' | Out-File (Join-Path $src 'a.txt')
    'b' | Out-File (Join-Path $src 'b.txt')
    'c' | Out-File (Join-Path $src 'podmapa\čćž.txt')
    $blob = New-Object byte[] 200KB
    1..1500 | ForEach-Object { [IO.File]::WriteAllBytes((Join-Path $src "podmapa\f$_.bin"), $blob) }
    $tbSrc.Text = $src
    $tbDst.Text = $dst
    $chkLog.Checked = $false
    $cbThreads.SelectedIndex = 2
    foreach ($pass in 1, 2) {
        Write-Output "--- pass $pass"
        Write-Output $tbCmd.Text
        Start-Copy
        $script:proc.WaitForExit()
        End-Count
        Write-Output "count phase total: $($script:total)"
        Start-Phase2
        $seen = New-Object System.Collections.Generic.List[int]
        while (-not $script:proc.HasExited) {
            Start-Sleep -Milliseconds 200
            Read-Progress
            $seen.Add((Get-Percent))
        }
        Read-Progress
        Write-Output ("percent samples: " + (($seen | Select-Object -Unique) -join ' '))
        Write-Output "copied lines counted: $($script:done)"
        Write-Output (Get-Summary $script:proc.ExitCode)
    }
    Remove-Item -LiteralPath $root -Recurse -Force
    return
}

[void]$form.ShowDialog()
