# Test window for tools/plocha_zkouska.py (quest:58). ASCII only: Windows PowerShell 5 reads files without BOM as ANSI.
# Everything shown comes from the JSON spec; the window writes its state (what is filled in, what was saved) to a file.
# It closes itself when "<stav>.konec" appears or after zivotSekund, so nobody has to kill it.
param([Parameter(Mandatory=$true)][string]$Zadani)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
# "neprusvitne" = the window hides its controls from UI Automation, like WhatsApp (WebView2) does: only a screenshot helps.
Add-Type -ReferencedAssemblies PresentationFramework, PresentationCore, WindowsBase, System.Xaml -TypeDefinition @'
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation.Peers;
public class ZkouskaPeer : WindowAutomationPeer {
    public ZkouskaPeer(Window w) : base(w) {}
    protected override List<AutomationPeer> GetChildrenCore() { return null; }
}
public class ZkouskaOkno : Window {
    public bool Neprusvitne;
    protected override AutomationPeer OnCreateAutomationPeer() {
        return Neprusvitne ? new ZkouskaPeer(this) : new WindowAutomationPeer(this);
    }
}
'@
$z = Get-Content -LiteralPath $Zadani -Raw -Encoding UTF8 | ConvertFrom-Json
$okno = New-Object ZkouskaOkno
$okno.Neprusvitne = [bool]$z.neprusvitne
$okno.Title = $z.nazev
$okno.Width = 760; $okno.Height = 620
$okno.WindowStartupLocation = 'Manual'
$plocha = [Windows.SystemParameters]::WorkArea      # middle of the screen: Abyssa likes to sit near the edges
$okno.Left = [Math]::Max(0, $plocha.Left + ($plocha.Width - $okno.Width) / 2 - 30 + [int]$z.posun)
$okno.Top = [Math]::Max(0, $plocha.Top + ($plocha.Height - $okno.Height) / 2 - 30 + [int]$z.posun)
$okno.ShowActivated = $false      # do not take the keyboard away from the user
$okno.FontSize = 15
$karty = New-Object Windows.Controls.TabControl
$pole = [ordered]@{}
foreach ($k in $z.karty) {
    $karta = New-Object Windows.Controls.TabItem
    $karta.Header = $k.nazev
    $posuv = New-Object Windows.Controls.ScrollViewer
    $posuv.VerticalScrollBarVisibility = 'Auto'
    $sloupec = New-Object Windows.Controls.StackPanel
    $sloupec.Margin = '16'
    foreach ($r in $k.radky) {
        $t = New-Object Windows.Controls.TextBlock
        $t.Text = $r; $t.TextWrapping = 'Wrap'; $t.Margin = '0,3,0,3'
        [void]$sloupec.Children.Add($t)
    }
    foreach ($p in $k.pole) {
        $t = New-Object Windows.Controls.TextBlock
        $t.Text = $p.popisek; $t.Margin = '0,8,0,2'
        [void]$sloupec.Children.Add($t)
        if ($p.volby) {
            $skupina = New-Object Windows.Controls.StackPanel
            $skupina.Orientation = 'Horizontal'
            foreach ($v in $p.volby) {
                $b = New-Object Windows.Controls.RadioButton
                $b.Content = $v; $b.GroupName = $p.id; $b.Margin = '0,0,20,0'
                [void]$skupina.Children.Add($b)
            }
            [void]$sloupec.Children.Add($skupina)
            $pole[$p.id] = $skupina
        } else {
            $e = New-Object Windows.Controls.TextBox
            $e.Padding = '4'; $e.MaxWidth = 420; $e.HorizontalAlignment = 'Left'; $e.Width = 420
            [void]$sloupec.Children.Add($e)
            $pole[$p.id] = $e
        }
    }
    if ($k.pole) {
        $u = New-Object Windows.Controls.Button
        $u.Content = $z.tlacitko; $u.Margin = '0,16,0,0'; $u.Padding = '14,6,14,6'; $u.HorizontalAlignment = 'Left'
        $u.Add_Click({ $script:ulozeno = Hodnoty; Zapis })
        [void]$sloupec.Children.Add($u)
    }
    $posuv.Content = $sloupec
    $karta.Content = $posuv
    [void]$karty.Items.Add($karta)
}
$okno.Content = $karty
$script:ulozeno = $null
$script:posledni = ''
function Hodnoty {
    $h = [ordered]@{}
    foreach ($id in $pole.Keys) {
        $e = $pole[$id]
        if ($e -is [Windows.Controls.TextBox]) { $h[$id] = [string]$e.Text }
        else {
            $h[$id] = ''
            foreach ($b in $e.Children) { if ($b.IsChecked) { $h[$id] = [string]$b.Content } }
        }
    }
    $h
}
function Zapis {
    $handle = (New-Object Windows.Interop.WindowInteropHelper $okno).Handle.ToInt64()
    $json = [ordered]@{ id = ('0x{0:X}' -f $handle); pid = $PID; program = (Get-Process -Id $PID).ProcessName
        vyplneno = (Hodnoty); ulozeno = $script:ulozeno } | ConvertTo-Json -Depth 4
    if ($json -eq $script:posledni) { return }
    # Whole file at once, so the reader never sees half of it.
    [IO.File]::WriteAllText($z.stav + '.nove', $json, (New-Object Text.UTF8Encoding $false))
    if (Test-Path -LiteralPath $z.stav) { [IO.File]::Replace($z.stav + '.nove', $z.stav, [NullString]::Value) }
    else { [IO.File]::Move($z.stav + '.nove', $z.stav) }
    $script:posledni = $json
}
$konec = (Get-Date).AddSeconds([int]$z.zivotSekund)
$hodiny = New-Object Windows.Threading.DispatcherTimer
$hodiny.Interval = [TimeSpan]::FromMilliseconds(300)
$hodiny.Add_Tick({
    if ((Test-Path -LiteralPath ($z.stav + '.konec')) -or (Get-Date) -gt $konec) { $okno.Close(); return }
    try { Zapis } catch { }      # reader may hold the file for a moment; next tick tries again
})
$okno.Add_ContentRendered({ $hodiny.Start() })
[void]$okno.ShowDialog()
