param(
    [switch]$SmokeTest,
    [string]$PreviewPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
if (-not $SmokeTest) {
    Add-Type @'
using System.Runtime.InteropServices;
public static class PuddingKeyboard {
    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int key);
}
'@
}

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
        <Image x:Name="Pet" Canvas.Left="35" Canvas.Top="21" Width="238" Height="157"
               RenderTransformOrigin=".19,.96" AutomationProperties.Name="布丁">
            <Image.RenderTransform>
                <TransformGroup>
                    <ScaleTransform x:Name="PetScale"/>
                    <TranslateTransform x:Name="PetOffset"/>
                </TransformGroup>
            </Image.RenderTransform>
        </Image>
        <Border Canvas.Left="51" Canvas.Top="173" Width="152" Height="32" CornerRadius="7"
                Background="#ABD0A0" BorderBrush="#624333" BorderThickness="2,1,2,3"
                RenderTransformOrigin=".5,.5">
            <Border.RenderTransform>
                <SkewTransform AngleX="-19"/>
            </Border.RenderTransform>
            <Canvas x:Name="Keys" Background="#FFF1D7"/>
        </Border>
        <Border Canvas.Left="17" Canvas.Top="179" Width="23" Height="28" CornerRadius="10"
                Background="#FFF2DC" BorderBrush="#624333" BorderThickness="1,1,1,2"
                RenderTransformOrigin=".5,.5">
            <Border.RenderTransform><RotateTransform Angle="21"/></Border.RenderTransform>
            <Border Width="3" Height="7" Margin="0,4,0,0" VerticalAlignment="Top"
                    HorizontalAlignment="Center" CornerRadius="2" Background="#B98261"/>
        </Border>
        <Border x:Name="Bubble" Canvas.Left="151" Canvas.Top="0" Padding="12,5"
                Background="#FFF4D9" BorderBrush="#744936" BorderThickness="1.5"
                CornerRadius="14" Opacity="0" IsHitTestVisible="False">
            <Border.RenderTransform><TranslateTransform x:Name="BubbleOffset"/></Border.RenderTransform>
            <TextBlock x:Name="BubbleLabel" Foreground="#704731" FontSize="16"
                       FontWeight="SemiBold" FontFamily="Segoe UI, Microsoft YaHei UI"/>
        </Border>
    </Canvas>
</Window>
'@
$reader = New-Object System.Xml.XmlNodeReader $layout
$window = [Windows.Markup.XamlReader]::Load($reader)
$stage = $window.FindName('Stage')
$pet = $window.FindName('Pet')
$scale = $window.FindName('PetScale')
$offset = $window.FindName('PetOffset')
$bubble = $window.FindName('Bubble')
$bubbleLabel = $window.FindName('BubbleLabel')
$bubbleOffset = $window.FindName('BubbleOffset')
$keys = $window.FindName('Keys')

$image = New-Object Windows.Media.Imaging.BitmapImage
$image.BeginInit()
$image.UriSource = [Uri](Join-Path $PSScriptRoot 'pudding.png')
$image.CacheOption = 'OnLoad'
$image.EndInit()
$image.Freeze()
$pet.Source = $image

$normalKey = [Windows.Media.BrushConverter]::new().ConvertFromString('#EBD3AC')
$activeKey = [Windows.Media.BrushConverter]::new().ConvertFromString('#E99167')
$caps = [System.Collections.Generic.List[Windows.Shapes.Rectangle]]::new()
for ($row = 0; $row -lt 3; $row++) {
    for ($column = 0; $column -lt 14; $column++) {
        if ($row -eq 2 -and $column -in 5,6,7,8) { continue }
        $cap = [Windows.Shapes.Rectangle]::new()
        $cap.Width = if ($row -eq 2 -and $column -eq 4) { 48 } else { 8 }
        $cap.Height = 5
        $cap.RadiusX = $cap.RadiusY = 1.5
        $cap.Fill = $normalKey
        [Windows.Controls.Canvas]::SetLeft($cap, 5 + $column * 10)
        [Windows.Controls.Canvas]::SetTop($cap, 4 + $row * 8)
        [void]$keys.Children.Add($cap)
        $caps.Add($cap)
    }
}

if ($SmokeTest) {
    $size = [Windows.Size]::new($window.Width, $window.Height)
    $stage.Measure($size)
    $stage.Arrange([Windows.Rect]::new($size))
    $stage.UpdateLayout()
    if ($image.PixelWidth -lt 1 -or $caps.Count -ne 38) {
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
    TypeAt = -1000; PetAt = -1000; ActiveAt = 0; Highlight = $null
    Held = $false; MouseDown = $null
}
$menu = [Windows.Controls.ContextMenu]::new()
$typing = [Windows.Controls.MenuItem]::new()
$typing.Header = '跟着我打字'
$typing.IsCheckable = $typing.IsChecked = $true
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
    if ($null -eq $state.MouseDown) { return }
    $state.MouseDown = $null
    $stage.ReleaseMouseCapture()
    $state.PetAt = $state.ActiveAt = $clock.ElapsedMilliseconds
})
$stage.Add_LostMouseCapture({ $state.MouseDown = $null })
$window.Add_PreviewKeyDown({
    param($sender, $eventArgs)
    if ($eventArgs.Key -eq 'Escape') { $window.Close() }
})

$workArea = [Windows.SystemParameters]::WorkArea
$window.Left = $workArea.Right - $window.Width - 24
$window.Top = $workArea.Bottom - $window.Height - 20
$keyCodes = @(8, 9, 13, 32) + (48..57) + (65..90) + (96..111) + (186..192) + (219..222)
$timer = [Windows.Threading.DispatcherTimer]::new()
$timer.Interval = [TimeSpan]::FromMilliseconds(25)
$timer.Add_Tick({
    $now = $clock.ElapsedMilliseconds
    $pressed = $false
    if ($typing.IsChecked) {
        foreach ($keyCode in $keyCodes) {
            if ([PuddingKeyboard]::GetAsyncKeyState($keyCode) -lt 0) {
                $pressed = $true
                break
            }
        }
    }
    if ($pressed -and (-not $state.Held -or ($now - $state.TypeAt) -gt 145)) {
        $state.TypeAt = $state.ActiveAt = $now
        if ($state.Highlight) { $state.Highlight.Fill = $normalKey }
        $state.Highlight = $caps[(Get-Random -Maximum $caps.Count)]
        $state.Highlight.Fill = $activeKey
    }
    $state.Held = $pressed
    $tap = [Math]::Max(0, 1 - ($now - $state.TypeAt) / 135)
    if ($tap -eq 0 -and $state.Highlight) {
        $state.Highlight.Fill = $normalKey
        $state.Highlight = $null
    }
    $petAge = $now - $state.PetAt
    $bounce = if ($petAge -lt 400) { [Math]::Sin([Math]::PI * $petAge / 400) } else { 0 }
    $scale.ScaleX = 1 + .035 * $tap
    $scale.ScaleY = 1 + .012 * [Math]::Sin($now / 420) - .043 * $tap
    $offset.Y = 5 * $tap - 11 * $bounce
    if ($petAge -lt 1050) {
        $bubbleLabel.Text = '♥'
        $bubble.Opacity = [Math]::Min(1, (1050 - $petAge) / 300)
        $bubbleOffset.Y = -8 * $petAge / 1050
    } elseif (($now - $state.ActiveAt) -gt 28000) {
        $bubbleLabel.Text = 'Z z'
        $bubble.Opacity = .7 + .2 * [Math]::Sin($now / 460)
        $bubbleOffset.Y = -2
    } else {
        $bubble.Opacity = 0
    }
})
$window.Add_Closed({ $timer.Stop() })
$timer.Start()
[void]$window.ShowDialog()
