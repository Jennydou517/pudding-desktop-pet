param(
    [switch]$SmokeTest,
    [string]$PreviewPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
Add-Type -Path (Join-Path $PSScriptRoot 'PuddingMotion.cs') -ReferencedAssemblies @(
    [Windows.Point].Assembly.Location
    [Windows.Media.Imaging.BitmapSource].Assembly.Location
    [Windows.Markup.IComponentConnector].Assembly.Location
)

[xml]$layout = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="布丁桌宠" Width="290" Height="217" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" ResizeMode="NoResize"
        Topmost="True" ShowInTaskbar="False" ShowActivated="False"
        UseLayoutRounding="True" SnapsToDevicePixels="True">
    <Canvas x:Name="Stage">
        <Ellipse Canvas.Left="28" Canvas.Top="185" Width="227" Height="22" IsHitTestVisible="False">
            <Ellipse.Fill>
                <RadialGradientBrush>
                    <GradientStop Offset="0" Color="#60391711"/>
                    <GradientStop Offset="1" Color="#00391711"/>
                </RadialGradientBrush>
            </Ellipse.Fill>
        </Ellipse>
        <Path Fill="Transparent" AutomationProperties.Name="布丁"
              Data="M 50,89 C 54,42 59,22 69,25 L 98,44 L 116,43 L 138,24
                    C 147,15 156,42 155,65 C 193,67 209,87 221,126
                    C 242,132 257,118 268,127 C 284,142 246,164 218,158
                    C 208,178 179,181 139,176 L 109,176 L 90,156 L 52,171
                    C 38,172 36,164 46,151 L 78,115 C 56,112 45,104 50,89 Z"/>
        <Border Canvas.Left="57" Canvas.Top="176" Width="155" Height="31" CornerRadius="7"
                Background="#ABD0A0" BorderBrush="#624333" BorderThickness="2,1,2,3"
                RenderTransformOrigin=".5,.5">
            <Border.RenderTransform>
                <SkewTransform AngleX="-19"/>
            </Border.RenderTransform>
            <Canvas x:Name="Keys" Background="#FFF1D7"/>
        </Border>
        <Border Canvas.Left="15" Canvas.Top="179" Width="26" Height="30" CornerRadius="10"
                Background="#FFF2DC" BorderBrush="#624333" BorderThickness="1,1,1,2"
                RenderTransformOrigin=".5,.5">
            <Border.RenderTransform><RotateTransform Angle="21"/></Border.RenderTransform>
            <Grid>
                <Border x:Name="MouseLeft" Width="8" Height="10" Margin="3,3,0,0" CornerRadius="4,1,1,2"
                        HorizontalAlignment="Left" VerticalAlignment="Top"/>
                <Border x:Name="MouseRight" Width="8" Height="10" Margin="0,3,3,0" CornerRadius="1,4,2,1"
                        HorizontalAlignment="Right" VerticalAlignment="Top"/>
                <Border x:Name="MouseWheel" Width="3" Height="7" Margin="0,4,0,0" VerticalAlignment="Top"
                        HorizontalAlignment="Center" CornerRadius="2" Background="#B98261"/>
            </Grid>
        </Border>
        <Image x:Name="Pet" Width="290" Height="217" IsHitTestVisible="False"/>
        <Canvas x:Name="Labels" IsHitTestVisible="False"/>
    </Canvas>
</Window>
'@
$reader = New-Object System.Xml.XmlNodeReader $layout
$window = [Windows.Markup.XamlReader]::Load($reader)
$stage = $window.FindName('Stage')
$pet = $window.FindName('Pet')
$keys = $window.FindName('Keys')
$labels = $window.FindName('Labels')
$mouseWheel = $window.FindName('MouseWheel')
$mouseLeft = $window.FindName('MouseLeft')
$mouseRight = $window.FindName('MouseRight')

$image = New-Object Windows.Media.Imaging.BitmapImage
$image.BeginInit()
$image.UriSource = [Uri](Join-Path $PSScriptRoot 'pudding.png')
$image.CacheOption = 'OnLoad'
$image.EndInit()
$image.Freeze()
$paws = [Pudding.Forepaws]::new($image)
$pet.Source = $paws.Image
$paws.Move(2, -10, 0, -4)

$normalKey = [Windows.Media.BrushConverter]::new().ConvertFromString('#EBD3AC')
$activeKey = [Windows.Media.BrushConverter]::new().ConvertFromString('#E99167')
$wheelColor = $mouseWheel.Background
$labelBackground = [Windows.Media.BrushConverter]::new().ConvertFromString('#FFF4D9')
$labelForeground = [Windows.Media.BrushConverter]::new().ConvertFromString('#634039')
$caps = @{}
$rows = @(
    ,@('Esc','1','2','3','4','5','6','7','8','9','0','-','=','退格')
    ,@('Tab','q','w','e','r','t','y','u','i','o','p','[',']','\')
    ,@('Caps','a','s','d','f','g','h','j','k','l',';',"'","回车")
    ,@('Shift','z','x','c','v','b','n','m',',','.','/','↑','Delete')
    ,@('Ctrl','Win','Alt','空格','←','↓','→')
)
for ($row = 0; $row -lt $rows.Count; $row++) {
    $left = 5
    foreach ($name in $rows[$row]) {
        $cap = [Windows.Shapes.Rectangle]::new()
        $cap.Width = switch ($name) {
            '空格' { 67 }
            { $_ -in 'Shift','Caps','回车','Delete' } { 13 }
            default { 8 }
        }
        $cap.Height = 3.5
        $cap.RadiusX = $cap.RadiusY = 1
        $cap.Fill = $normalKey
        [Windows.Controls.Canvas]::SetLeft($cap, $left)
        [Windows.Controls.Canvas]::SetTop($cap, 2.5 + $row * 5)
        [void]$keys.Children.Add($cap)
        $caps[$name] = $cap
        $left += $cap.Width + 2
    }
}

function Show-InputLabel($inputEvent, $at, $serial) {
    $mouse = $inputEvent.Kind -ne [Pudding.InputKind]::Key
    $caption = [Windows.Controls.TextBlock]::new()
    $caption.Text = $inputEvent.Label
    $caption.FontFamily = 'Segoe UI, Microsoft YaHei UI'
    $caption.FontSize = 15
    $caption.FontWeight = 'SemiBold'
    $caption.Foreground = $labelForeground
    $tag = [Windows.Controls.Border]::new()
    $tag.Child = $caption
    $tag.Background = $labelBackground
    $tag.BorderBrush = $labelForeground
    $tag.BorderThickness = [Windows.Thickness]::new(1)
    $tag.CornerRadius = [Windows.CornerRadius]::new(7)
    $tag.Padding = [Windows.Thickness]::new(7, 2, 7, 2)
    $baseline = if ($mouse) { 142 } else { 134 }
    [Windows.Controls.Canvas]::SetLeft($tag, $(if ($mouse) { 8 + 47 * ($serial % 2) } else { 64 + 36 * ($serial % 3) }))
    [Windows.Controls.Canvas]::SetTop($tag, $baseline)
    $tag.Tag = @{ At = $at; Baseline = $baseline }
    [void]$labels.Children.Add($tag)
}

function Update-Pose($inputEvent, [double]$progress, [bool]$secondPaw) {
    $targetX = if ($inputEvent.Kind -eq [Pudding.InputKind]::Key) { 25 } else { -17 }
    $targetY = if ($inputEvent.Kind -eq [Pudding.InputKind]::Key) { 8 } else { 17 }
    $restX = 2
    $restY = -10
    if ($secondPaw) {
        $targetX = 5
        $targetY = 18
        $restX = 0
        $restY = -4
    }
    if ($progress -lt .45) {
        $approach = $progress / .45
        $x = $restX + ($targetX - $restX) * $approach
        $y = $restY + ($targetY - $restY) * $approach - 11 * [Math]::Sin([Math]::PI * $approach)
    } else {
        $return = ($progress - .45) / .55
        $x = $targetX + ($restX - $targetX) * $return
        $y = $targetY + ($restY - $targetY) * $return - 6 * [Math]::Sin([Math]::PI * $return)
    }
    if ($secondPaw) {
        $paws.Move(2, -10, $x, $y)
    } else {
        $paws.Move($x, $y, 0, -4)
    }
}

if ($SmokeTest) {
    $size = [Windows.Size]::new($window.Width, $window.Height)
    $stage.Measure($size)
    $stage.Arrange([Windows.Rect]::new($size))
    $stage.UpdateLayout()
    if ($image.PixelWidth -lt 1 -or $caps.Count -ne 61 -or
        [Windows.Controls.Canvas]::GetTop($caps['h']) -eq [Windows.Controls.Canvas]::GetTop($caps['i'])) {
        throw '桌宠图片或键盘加载失败。'
    }
    if ($PreviewPath) {
        $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(290, 217, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
        $bitmap.Render($stage)
        $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
        $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
        $stream = [IO.File]::Create($PreviewPath)
        try { $encoder.Save($stream) } finally { $stream.Dispose() }
    }
    return
}

$clock = [Diagnostics.Stopwatch]::StartNew()
$state = @{
    Feed = $null; Action = $null; Start = 0; Duration = 0; Impact = $false
    Serial = 0; MouseDown = $null; Highlight = $null
    SecondPaw = $false; NextTypingPawIsSecond = $false
}
$menu = [Windows.Controls.ContextMenu]::new()
$typing = [Windows.Controls.MenuItem]::new()
$typing.Header = '跟随键盘和鼠标'
$typing.IsCheckable = $typing.IsChecked = $true
$typing.Add_Click({
    if ($null -eq $state.Feed) { return }
    $state.Feed.Enabled = $typing.IsChecked
    if (-not $typing.IsChecked) {
        $state.Action = $null
        $labels.Children.Clear()
    }
})
[void]$menu.Items.Add($typing)
$pin = [Windows.Controls.MenuItem]::new()
$pin.Header = '置顶'
$pin.IsCheckable = $pin.IsChecked = $true
$pin.Add_Click({ $window.Topmost = $pin.IsChecked })
[void]$menu.Items.Add($pin)
$quit = [Windows.Controls.MenuItem]::new()
$quit.Header = '退出布丁'
$quit.Add_Click({ $window.Close() })
[void]$menu.Items.Add($quit)
$stage.ContextMenu = $menu

$stage.Add_PreviewMouseLeftButtonDown({
    param($sender, $eventArgs)
    $state.MouseDown = $eventArgs.GetPosition($stage)
    [void]$stage.CaptureMouse()
})
$stage.Add_PreviewMouseMove({
    param($sender, $eventArgs)
    if ($null -eq $state.MouseDown -or $eventArgs.LeftButton -ne 'Pressed') { return }
    $delta = $eventArgs.GetPosition($stage) - $state.MouseDown
    if ($delta.Length -lt 5) { return }
    $state.MouseDown = $null
    $stage.ReleaseMouseCapture()
    $window.DragMove()
})
$stage.Add_PreviewMouseLeftButtonUp({
    $state.MouseDown = $null
    $stage.ReleaseMouseCapture()
})
$stage.Add_LostMouseCapture({ $state.MouseDown = $null })
$window.Add_PreviewKeyDown({
    param($sender, $eventArgs)
    if ($eventArgs.Key -eq 'Escape') { $window.Close() }
})

$workArea = [Windows.SystemParameters]::WorkArea
$window.Left = $workArea.Right - $window.Width - 24
$window.Top = $workArea.Bottom - $window.Height - 20
$timer = [Windows.Threading.DispatcherTimer]::new()
$timer.Interval = [TimeSpan]::FromMilliseconds(16)
$timer.Add_Tick({
    $now = $clock.ElapsedMilliseconds
    foreach ($tag in @($labels.Children)) {
        $age = $now - $tag.Tag.At
        if ($age -ge 550) {
            $labels.Children.Remove($tag)
            continue
        }
        [Windows.Controls.Canvas]::SetTop($tag, $tag.Tag.Baseline - $age * .057)
        $tag.Opacity = [Math]::Min(1, (550 - $age) / 180)
    }
    if ($state.Action -and $state.Impact -and ($now - $state.Start) -ge $state.Duration) {
        $state.Action = $null
    }
    if ($null -eq $state.Action -and $state.Feed) {
        $state.Action = $state.Feed.Read()
        $state.Start = $now
        $state.Impact = $false
        $state.SecondPaw = $false
        if ($state.Action) {
            if ($state.Action.Kind -eq 'Key') {
                $state.SecondPaw = $state.NextTypingPawIsSecond
                $state.NextTypingPawIsSecond = -not $state.NextTypingPawIsSecond
                $state.Duration = if ($state.Feed.PendingCount -ge 3) { 60 } else { 112 }
            } else {
                $state.Duration = if ($state.Feed.PendingCount -ge 3) { 80 } else { 165 }
            }
        }
    }
    if ($state.Highlight) {
        $state.Highlight.Fill = $normalKey
        $state.Highlight = $null
    }
    $mouseLeft.Background = $mouseRight.Background = $null
    $mouseWheel.Background = $wheelColor
    if ($state.Action) {
        $progress = ($now - $state.Start) / $state.Duration
        if ($progress -ge .45 -and -not $state.Impact) {
            # Always render the contact pose, even if a slow frame crosses it.
            $progress = .45
            Show-InputLabel $state.Action $now ($state.Serial++)
            $state.Impact = $true
        }
        Update-Pose $state.Action $progress $state.SecondPaw
        if ($progress -ge .37 -and $progress -le .8) {
            switch ($state.Action.Kind) {
                'Key' {
                    $cap = $caps[$state.Action.Label]
                    if ($cap) {
                        $state.Highlight = $cap
                        $cap.Fill = $activeKey
                    }
                }
                'LeftClick' { $mouseLeft.Background = $activeKey }
                'RightClick' { $mouseRight.Background = $activeKey }
                'MiddleClick' { $mouseWheel.Background = $activeKey }
            }
        }
    } else {
        $paws.Move(2, -10, 0, -4)
    }
})
$window.Add_SourceInitialized({
    $interop = [Windows.Interop.WindowInteropHelper]::new($window)
    $state.Feed = [Pudding.InputFeed]::new($interop.Handle)
    $timer.Start()
})
$window.Add_Closed({
    $timer.Stop()
    if ($state.Feed) { $state.Feed.Dispose() }
})
[void]$window.ShowDialog()
