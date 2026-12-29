function Control([string]$name) {
    $item = $ui.Root.FindName($name)
    Check ($null -ne $item) "control $name"
    return $item
}
function Click([string]$name) {
    $button = Control $name
    Check ($button.IsEnabled) "enabled $name"
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}
function Flush-Layout {
    [Windows.Threading.Dispatcher]::CurrentDispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
}
function Render-Shelf([string]$name, [int]$width=1216, [int]$height=770) {
    $view = $ui.Root
    $view.Measure([Windows.Size]::new($width,$height))
    $view.Arrange([Windows.Rect]::new(0,0,$width,$height))
    $view.UpdateLayout()
    Flush-Layout
    $view.UpdateLayout()
    Check ($view.ActualWidth -le $width -and $view.ActualHeight -le $height) "window bounds $($view.ActualWidth),$($view.ActualHeight) vs $width,$height"
    $image = [Windows.Media.Imaging.RenderTargetBitmap]::new($width,$height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $image.Render($view)
    if ($Screens) {
        [void][IO.Directory]::CreateDirectory($Screens)
        $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
        $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
        $stream = [IO.File]::Create((Join-Path $Screens "$name.png"))
        try { $encoder.Save($stream) } finally { $stream.Dispose() }
    }
}
function Wait-Scan {
    $limit = [datetime]::UtcNow.AddSeconds(30)
    while ($ui.Busy -and [datetime]::UtcNow -lt $limit) {
        Flush-Layout
        Start-Sleep -Milliseconds 10
    }
    Check (!$ui.Busy) 'scan finishes'
    Flush-Layout
}
[Threading.Thread]::CurrentThread.CurrentUICulture = [Globalization.CultureInfo]::GetCultureInfo('zh-CN')
$pref = "$temp\preferences\language"
$ui = [Quire.Shelf]::new($pref)
Check (!$ui.Zh -and !(Test-Path $pref) -and (Control 'Welcome').Visibility -eq 'Visible') 'English first run'
Render-Shelf en
$ui.Start([string[]]@("$good\North","$good\South"))
Check ($ui.Busy) 'background scan'
Click Chinese
Check $ui.Zh 'language during scan'
Click English
Wait-Scan
$list = Control Books
Check ($list.Items.Count -eq 100) 'real GUI scan'
Render-Shelf preview
$entry = $list.ItemContainerGenerator.ContainerFromIndex(0)
Check ($null -ne $entry -and (($list.ActualHeight - 2) % $entry.ActualHeight) -lt 10) 'shelf shows whole rows'
$list.SelectedIndex = 42
function Scroll-Host([Windows.DependencyObject]$parent) {
    if ($parent -is [Windows.Controls.ScrollViewer]) { return $parent }
    for ($index=0; $index -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($parent); $index++) {
        $found = Scroll-Host ([Windows.Media.VisualTreeHelper]::GetChild($parent,$index))
        if ($null -ne $found) { return $found }
    }
}
$hostView = Scroll-Host $list
$hostView.ScrollToVerticalOffset(40)
Flush-Layout
Render-Shelf scroll
Check ($hostView.VerticalOffset -eq 40 -and $null -ne $list.ItemContainerGenerator.ContainerFromIndex(42)) "offscreen scroll to selected item, offset $($hostView.VerticalOffset)"
Click Chinese
Flush-Layout
Render-Shelf switch
Check ($hostView.VerticalOffset -eq 40 -and $list.SelectedIndex -eq 42 -and $null -ne $list.ItemContainerGenerator.ContainerFromIndex(42)) "scroll and selection on language switch, offset $($hostView.VerticalOffset)"
Click English
Click Series
$groups = Control Groups
Check ($groups.Items.Count -eq 10) 'series facets'
$groups.SelectedIndex = 0
Check ($list.Items.Count -eq 10) 'series selection'
$list.SelectedIndex = 1
$selected = $list.SelectedItem.Path
Render-Shelf action
Click PathToggle
Check ((Control FullPath).Text -ceq $selected -and (Control FullPath).Visibility -eq 'Visible') 'show exact path'
Click PathToggle
$script:target = $null
$ui.Launch = [Action[Diagnostics.ProcessStartInfo]]{param($info) $script:target = $info}
Click Locate
Check ($script:target.FileName -eq (Join-Path $env:WINDIR 'explorer.exe') -and $script:target.Arguments -ceq ('/select,"' + $selected + '"')) 'locate exact file without launching shell'
$query = Control Query
$query.Text = 'Copper'
Check ($list.Items.Count -eq 1) 'search within group'
Click Chinese
Check ($ui.Zh -and $list.SelectedItem.Path -ceq $selected -and $query.Text -ceq 'Copper' -and $groups.SelectedIndex -eq 0) 'retain selection, query and facet'
Check ((Control 'LocateText').Text -eq '定位原文件') 'Chinese command'
Check (([Quire.Shelf]::new($pref)).Zh) 'saved Chinese'
Click Reset
Click Missing
(Control Field).SelectedIndex = 4
Check ($list.Items.Count -eq 20) 'missing volume filter'
Check (($groups.Items | Measure-Object -Property Count -Sum).Sum -eq 20) 'counts match field filter'
$list.SelectedIndex = 18
$hostView.ScrollToVerticalOffset(13)
Flush-Layout
Check ($list.SelectedItem.Display -like '潮间带手札*') 'untranslated CJK title'
Render-Shelf zh
$ui.SavePath = [Func[string]]{return "$temp\filtered.csv"}
Click Export
Check (@(Import-Csv "$temp\filtered.csv" -Encoding UTF8).Count -eq 20) 'export filtered view'
Click Export
Check ((Control Status).Text.Contains('保存失败')) 'no overwrite with retry guidance'
Click English
Check (!$ui.Zh -and $list.Items.Count -eq 20 -and !([Quire.Shelf]::new($pref)).Zh) 'retained filter and English persisted'
$ui.Start($roots)
Wait-Scan
Click Skipped
Check ($list.Items.Count -eq $cases.Count -and !(Control Locate).IsEnabled) 'skip reasons'
Render-Shelf skipped 950 580
Click All
Click Authors
$groups.SelectedItem = @($groups.Items | Where-Object Name -eq '沈砚')[0]
Check ($list.Items.Count -eq 10) 'author facet'
$query.Text = 'No match here'
Check ($list.Items.Count -eq 0 -and !(Control Export).IsEnabled) 'empty search'
Click Reset
Check ($list.Items.Count -eq 100) 'recover search'
$ui.Start($roots)
Click Cancel
Wait-Scan
Check ($list.Items.Count -eq 100) 'cancel retains prior snapshot'
$ui.Start([string[]]@($extras))
Wait-Scan
$query.Text = '雾'
Check ($list.Items.Count -eq 1) 'long title match'
Render-Shelf long 950 580
Click Clear
Check ($list.Items.Count -eq 0) 'clear only in memory'
$empty = [IO.Directory]::CreateDirectory("$temp\empty")
$ui.Start([string[]]@($empty.FullName))
Wait-Scan
Check ((Control Greeting).Text -like 'No EPUB*') 'empty folder'
New-Book (Join-Path $empty.FullName 'again.epub') 1
Click Rescan
Wait-Scan
Check ($list.Items.Count -eq 1) 'rescan after adding a file'
Remove-Item -LiteralPath (Join-Path $empty.FullName 'again.epub')
$script:target = $null
Click Locate
Check ($null -eq $script:target -and (Control Status).Text -like 'Cannot locate*') 'missing file, no shell'
Click Rescan
Wait-Scan
Check ($list.Items.Count -eq 0) 'remove stale row on refresh'
[IO.File]::WriteAllText($pref,'invalid')
Check (!([Quire.Shelf]::new($pref)).Zh) 'invalid preference falls back'
$ui = [Quire.Shelf]::new("$pref\impossible")
Click Chinese
Check ($ui.Zh -and (Control 'Status').Text.Length -gt 0) 'unwritable settings'
Click English
Check (!$ui.Zh) 'session continues'
Write-Output 'PASS offscreen WPF, language states, filtering, details, locate plan, export and recovery'
