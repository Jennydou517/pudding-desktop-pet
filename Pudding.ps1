param(
    [switch]$SmokeTest,
    [string]$PreviewPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
Add-Type -Path @((Join-Path $PSScriptRoot 'PuddingMotion.cs'), (Join-Path $PSScriptRoot 'PuddingAudio.cs')) -ReferencedAssemblies @(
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
    <Window.Resources>
        <ScaleTransform x:Key="PetScale" ScaleX=".88" ScaleY=".88" CenterX="137" CenterY="174"/>
    </Window.Resources>
    <Canvas x:Name="Stage">
        <Ellipse Canvas.Left="28" Canvas.Top="199" Width="227" Height="17" IsHitTestVisible="False">
            <Ellipse.Fill>
                <RadialGradientBrush>
                    <GradientStop Offset="0" Color="#60391711"/>
                    <GradientStop Offset="1" Color="#00391711"/>
                </RadialGradientBrush>
            </Ellipse.Fill>
        </Ellipse>
        <Path x:Name="SeatedHit" Fill="Transparent" AutomationProperties.Name="布丁"
              RenderTransform="{StaticResource PetScale}"
              Data="M 92,48 C 91,21 96,5 108,5 C 115,5 125,14 130,24
                    C 138,22 145,23 152,24 C 159,15 169,5 174,5 C 185,6 188,28 185,48
                    C 199,66 195,87 180,96 L 166,97 C 173,112 178,121 178,128
                    C 186,135 190,147 189,157 L 202,144 C 216,132 225,151 210,165
                    C 205,173 192,176 176,174 L 104,176 C 84,170 84,143 97,128
                    C 97,113 104,103 107,96 C 87,88 81,66 92,48 Z"/>
        <Path x:Name="ReachHit" Visibility="Collapsed" Fill="Transparent" AutomationProperties.Name="布丁"
              RenderTransform="{StaticResource PetScale}"
              Data="M 50,89 C 54,42 59,22 69,25 L 98,44 L 116,43 L 138,24
                    C 147,15 156,42 155,65 C 193,67 209,87 221,126
                    C 242,132 257,118 268,127 C 284,142 246,164 218,158
                    C 208,178 179,181 139,176 L 109,176 L 90,156 L 52,171
                    C 38,172 36,164 46,151 L 78,115 C 56,112 45,104 50,89 Z"/>
        <Border x:Name="KeyboardBody" Canvas.Left="57" Canvas.Top="183" Width="155" Height="31" CornerRadius="7"
                Background="#ABD0A0" BorderBrush="#624333" BorderThickness="2,1,2,3"
                RenderTransformOrigin=".5,.5">
            <Border.RenderTransform>
                <TransformGroup>
                    <SkewTransform AngleX="-19"/>
                    <RotateTransform Angle="180"/>
                </TransformGroup>
            </Border.RenderTransform>
            <Canvas x:Name="Keys" Background="#FFF1D7"/>
        </Border>
        <Border Canvas.Left="28" Canvas.Top="165" Width="26" Height="30" CornerRadius="10"
                Background="#FFF2DC" BorderBrush="#624333" BorderThickness="1,1,1,2"
                RenderTransformOrigin=".5,.5">
            <Border.RenderTransform>
                <TransformGroup>
                    <RotateTransform x:Name="MouseTilt" Angle="240"/>
                    <TranslateTransform x:Name="MouseNudge"/>
                </TransformGroup>
            </Border.RenderTransform>
            <Grid>
                <Border x:Name="MouseLeft" Width="8" Height="10" Margin="3,3,0,0" CornerRadius="4,1,1,2"
                        HorizontalAlignment="Left" VerticalAlignment="Top"/>
                <Border x:Name="MouseRight" Width="8" Height="10" Margin="0,3,3,0" CornerRadius="1,4,2,1"
                        HorizontalAlignment="Right" VerticalAlignment="Top"/>
                <Border x:Name="MouseWheel" Width="3" Height="7" Margin="0,4,0,0" VerticalAlignment="Top"
                        HorizontalAlignment="Center" CornerRadius="2" Background="#B98261"/>
                <Border Height="1" Margin="3,12,3,0" VerticalAlignment="Top" Background="#D7AE8B"/>
            </Grid>
        </Border>
        <Image x:Name="Pet" Width="290" Height="217" IsHitTestVisible="False"
               RenderTransform="{StaticResource PetScale}"/>
        <Canvas x:Name="Labels" IsHitTestVisible="False"/>
    </Canvas>
</Window>
'@
$reader = New-Object System.Xml.XmlNodeReader $layout
$window = [Windows.Markup.XamlReader]::Load($reader)
$stage = $window.FindName('Stage')
$pet = $window.FindName('Pet')
$seatedHit = $window.FindName('SeatedHit')
$reachHit = $window.FindName('ReachHit')
$keys = $window.FindName('Keys')
$labels = $window.FindName('Labels')
$mouseWheel = $window.FindName('MouseWheel')
$mouseLeft = $window.FindName('MouseLeft')
$mouseRight = $window.FindName('MouseRight')
$mouseTilt = $window.FindName('MouseTilt')
$mouseRestingAngle = $mouseTilt.Angle
$mouseNudge = $window.FindName('MouseNudge')

function Open-PetTexture($name) {
    $texture = [Windows.Media.Imaging.BitmapImage]::new()
    $texture.BeginInit()
    $texture.UriSource = [Uri](Join-Path $PSScriptRoot $name)
    $texture.CacheOption = 'OnLoad'
    $texture.EndInit()
    $texture.Freeze()
    return $texture
}
$seatedPose = [Pudding.PetPose]::new((Open-PetTexture 'pudding-seated.png'))
$sequence = [Pudding.SpriteSequence]::new(
    (Open-PetTexture 'pudding-actions.png'), (Open-PetTexture 'pudding-idle-actions.png'), $seatedPose.Image
)
$pet.Source = $seatedPose.Image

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
    $baseline = if ($mouse) { 127 } else { 126 }
    [Windows.Controls.Canvas]::SetLeft($tag, $(if ($mouse) { 8 + 47 * ($serial % 2) } else { 98 + 32 * ($serial % 3) }))
    [Windows.Controls.Canvas]::SetTop($tag, $baseline)
    if ($labels.Children.Count -ge 3) { $labels.Children.RemoveAt(0) }
    $tag.Tag = @{ At = $at; Baseline = $baseline }
    [void]$labels.Children.Add($tag)
}

function Ease-Motion([double]$fraction) {
    $t = [Math]::Min(1, [Math]::Max(0, $fraction))
    return $t * $t * (3 - 2 * $t)
}

function Show-Sprite([int[]]$frames, [double[]]$stops, [double]$position, [double]$closure = 0,
                     [double]$mouseX = 0, [double]$mouseY = 0) {
    for ($index = 1; $index -lt $frames.Count; $index++) {
        if ($position -gt $stops[$index]) { continue }
        $fraction = ($position - $stops[$index - 1]) / ($stops[$index] - $stops[$index - 1])
        $sequence.Show($frames[$index - 1], $frames[$index], (Ease-Motion $fraction), $closure, $mouseX, $mouseY)
        return
    }
    $sequence.Show($frames[-1], $frames[-1], 0, $closure)
}

function Get-DesktopPointer {
    if (-not $stage.IsLoaded) { return }
    $screen = [Pudding.InputFeed]::CursorPosition()
    if ($null -ne $screen) { return $stage.PointFromScreen($screen) }
}

function Update-MouseTracking {
    $pointer = Get-DesktopPointer
    if ($null -eq $pointer) { return }
    if ($null -eq $state.MouseOrigin) { $state.MouseOrigin = $pointer }
    $delta = $pointer - $state.MouseOrigin
    $targetX = [Math]::Min(7, [Math]::Max(-7, $delta.X * .17))
    $targetY = [Math]::Min(4, [Math]::Max(-4, $delta.Y * .15))
    $state.TrackMouseX += .36 * ($targetX - $state.TrackMouseX)
    $state.TrackMouseY += .36 * ($targetY - $state.TrackMouseY)
}

function Show-TypingStroke([double]$time) {
    if ($state.TypingCount -le 2) {
        $start = if ($state.ColdStart) { -1 } else { 10 }
        Show-Sprite @($start, 10, 11, 12, 10) @(0, .28, .55, .82, 1) $time
        return
    }
    $press = if ($state.SecondPaw) { 4 } else { 2 }
    $recovery = if ($state.SecondPaw) { 5 } else { 3 }
    if ($state.TypingCount -eq 3) {
        Show-Sprite @(10, 1, $press, $recovery, 1) @(0, .26, .55, .81, 1) $time
    } else {
        Show-Sprite @(1, $press, $recovery, 1) @(0, .55, .81, 1) $time
    }
}

function Show-MouseReach([double]$time) {
    # A brief concentrated squint, then a blink as the paw sweeps forward.
    $squint = .23 * [Math]::Sin([Math]::PI * $time)
    $blink = 1 - (Ease-Motion ([Math]::Abs($time - .73) / .17))
    Show-Sprite @($state.ReachFrom, 6, 7, 8, 9) @(0, .25, .49, .75, 1) $time ([Math]::Max($squint, $blink))
}

function Show-AfterTyping([double]$time) {
    if ($state.Grooming) {
        Show-Sprite @(-1, 19, 15, 16, 16, 15, 20, -1) @(0, .17, .32, .44, .61, .71, .86, 1) $time
    } else {
        Show-Sprite @(-1, 13, 17, 14, 14, 17, 18, -1) @(0, .16, .29, .42, .60, .71, .86, 1) $time
    }
}

function Show-IdleFlick([double]$time) {
    Show-Sprite @(-1, 21, 22, 23, 24, 23, 21, -1) @(0, .16, .33, .45, .58, .69, .85, 1) $time
}

function Register-DesktopClick($inputEvent, [long]$now) {
    Show-InputLabel $inputEvent $now ($state.Serial++)
    $sounds.Play($inputEvent.Kind)
    $state.MouseButton = $inputEvent.Kind
    $state.MouseShiftAtContact = $state.MouseShift
    $state.MousePulseTo = $now + 105
    $state.HoldUntil = $now + 335
}

function Update-Gaze($pose, $cursor) {
    $targetX = 0
    $targetY = 0
    if ($null -ne $cursor) {
        $direction = $cursor - $pose.EyeCenter
        $distance = [Math]::Max(63, $direction.Length)
        $targetX = $direction.X / $distance
        $targetY = $direction.Y / $distance
    }
    $state.LookX += .25 * ($targetX - $state.LookX)
    $state.LookY += .25 * ($targetY - $state.LookY)
    $pose.Look($state.LookX, $state.LookY)
}

if ($SmokeTest) {
    $size = [Windows.Size]::new($window.Width, $window.Height)
    $stage.Measure($size)
    $stage.Arrange([Windows.Rect]::new($size))
    $stage.UpdateLayout()
    if ($pet.Source -ne $seatedPose.Image -or $caps.Count -ne 61 -or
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
    LookX = 0.0; LookY = 0.0
    TypingAt = -1000; ColdStart = $true; ReachFrom = -1; TypingCount = 0; ReadyFrame = 10
    HoldUntil = 0; MousePulseTo = 0; MouseButton = $null
    MouseShift = 0.0; MouseShiftAtContact = 0.0
    MouseOrigin = $null; TrackMouseX = 0.0; TrackMouseY = 0.0
    ContactMouseX = 0.0; ContactMouseY = 0.0; MouseReturning = $false
    AfterTypingPending = $false; AfterTypingStart = -1; Grooming = $false; NextGroom = $false
    IdleFlickStart = -1; IdleFlickAt = 12000
}
$menu = [Windows.Controls.ContextMenu]::new()
$soundSettings = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'PuddingDesktopPet/sound.txt'
$soundEnabled = $true
try {
    if ([IO.File]::Exists($soundSettings)) {
        $soundEnabled = [IO.File]::ReadAllText($soundSettings).Trim() -ne 'off'
    }
} catch [IO.IOException], [UnauthorizedAccessException] {
    # Settings are optional on restricted Windows accounts.
}
$sounds = [Pudding.DesktopSounds]::new($soundEnabled, (Join-Path $PSScriptRoot 'keyboard-mx-brown.wav'))
$typing = [Windows.Controls.MenuItem]::new()
$typing.Header = '跟随键盘和鼠标'
$typing.IsCheckable = $typing.IsChecked = $true
$typing.Add_Click({
    if ($null -eq $state.Feed) { return }
    $state.Feed.Enabled = $typing.IsChecked
    $state.IdleFlickAt = $clock.ElapsedMilliseconds + 12000
    if (-not $typing.IsChecked) {
        $state.Action = $null
        $labels.Children.Clear()
        $state.TypingAt = -1000
        $state.AfterTypingPending = $false
        $state.AfterTypingStart = -1
        $state.IdleFlickStart = -1
    }
})
[void]$menu.Items.Add($typing)
$soundItem = [Windows.Controls.MenuItem]::new()
$soundItem.Header = '音效'
$soundItem.IsCheckable = $true
$soundItem.IsChecked = $soundEnabled
$soundItem.Add_Click({
    $sounds.Enabled = $soundItem.IsChecked
    try {
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $soundSettings))
        $setting = if ($sounds.Enabled) { 'on' } else { 'off' }
        [IO.File]::WriteAllText($soundSettings, $setting)
    } catch [IO.IOException], [UnauthorizedAccessException] {
        # Keep the selected setting for this session.
    }
})
[void]$menu.Items.Add($soundItem)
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
    if ($state.Action -and $state.Impact) {
        if ($state.Action.Kind -ne 'Key' -and $state.Feed.MouseButtonHeld -and -not $state.MouseReturning) {
            $state.HoldUntil = [Math]::Max($state.HoldUntil, $now + 145)
        }
        $deadline = if ($state.Action.Kind -eq 'Key') { $state.Start + $state.Duration } else { $state.HoldUntil + 385 }
        if ($now -ge $deadline) { $state.Action = $null }
    }
    if ($null -eq $state.Action -and $state.Feed) {
        $state.Action = $state.Feed.Read()
        if ($state.Action) {
            if ($pet.Source -eq $seatedPose.Image -or $state.AfterTypingStart -ge 0 -or $state.IdleFlickStart -ge 0) {
                $sequence.CaptureIdle($pet.Source)
            }
            $state.AfterTypingStart = -1
            $state.IdleFlickStart = -1
            $state.IdleFlickAt = $now + 12000
            $state.Start = $now
            $state.Impact = $false
            $state.ColdStart = $now - $state.TypingAt -ge 285
            if ($state.Action.Kind -eq 'Key') {
                $state.AfterTypingPending = $true
                if ($state.ColdStart) {
                    $state.TypingCount = 0
                    $state.NextTypingPawIsSecond = $true
                }
                $state.TypingCount++
                $state.ReadyFrame = if ($state.TypingCount -le 2) { 10 } else { 1 }
                $state.SecondPaw = $state.TypingCount -gt 2 -and $state.NextTypingPawIsSecond
                if ($state.TypingCount -gt 2) { $state.NextTypingPawIsSecond = -not $state.NextTypingPawIsSecond }
                $state.Duration = if ($state.ColdStart) { 166 } elseif ($state.Feed.PendingCount -ge 3) { 83 } else { 122 }
            } else {
                $state.AfterTypingPending = $false
                $state.ReachFrom = if ($state.ColdStart) { -1 } else { $state.ReadyFrame }
                $state.TypingAt = -1000
                $state.HoldUntil = 0
                $state.MousePulseTo = 0
                $state.MouseOrigin = Get-DesktopPointer
                $state.TrackMouseX = $state.TrackMouseY = 0.0
                $state.ContactMouseX = $state.ContactMouseY = 0.0
                $state.MouseReturning = $false
            }
        }
    }
    if ($state.Highlight) {
        $state.Highlight.Fill = $normalKey
        $state.Highlight = $null
    }
    $mouseLeft.Background = $mouseRight.Background = $null
    $mouseWheel.Background = $wheelColor
    $reaching = $state.Action -and $state.Action.Kind -ne [Pudding.InputKind]::Key
    $desired = $sequence.Image
    $shift = 0.0
    $mouseX = $mouseY = 0.0
    if ($reaching) {
        $elapsed = $now - $state.Start
        if (-not $state.Impact -and $elapsed -ge 450) {
            Register-DesktopClick $state.Action $now
            $state.Impact = $true
        }
        if (-not $state.Impact) {
            Show-MouseReach ($elapsed / 450)
        } elseif ($now -le $state.HoldUntil) {
            $next = $state.Feed.Peek()
            if ($next -and $next.Kind -ne 'Key' -and $now -ge $state.MousePulseTo) {
                Register-DesktopClick ($state.Feed.Read()) $now
            }
            $contactAge = $now - ($state.MousePulseTo - 105)
            if ($contactAge -lt 45) {
                $shift = $state.MouseShiftAtContact + (1 - $state.MouseShiftAtContact) * (Ease-Motion ($contactAge / 45))
            } else {
                $shift = 1 - .66 * (Ease-Motion (($contactAge - 45) / 105))
            }
            $focus = .34 * (1 - (Ease-Motion ($contactAge / 125)))
            Update-MouseTracking
            $mouseX = $state.ContactMouseX = $state.TrackMouseX - 4.5 * $shift
            $mouseY = $state.ContactMouseY = $state.TrackMouseY + 2.7 * $shift
            Show-Sprite @(9, 9) @(0, 1) 0 $focus ($mouseX / $pet.RenderTransform.ScaleX) ($mouseY / $pet.RenderTransform.ScaleY)
            if ($now -lt $state.MousePulseTo) {
                switch ($state.MouseButton) {
                    'LeftClick' { $mouseLeft.Background = $activeKey }
                    'RightClick' { $mouseRight.Background = $activeKey }
                    'MiddleClick' { $mouseWheel.Background = $activeKey }
                }
            }
        } else {
            $state.MouseReturning = $true
            $return = ($now - $state.HoldUntil) / 385
            $release = 1 - (Ease-Motion ($return / .25))
            $shift = .34 * $release
            $mouseX = $state.ContactMouseX * $release
            $mouseY = $state.ContactMouseY * $release
            Show-Sprite @(9, 8, 7, 6, -1) @(0, .25, .5, .75, 1) $return 0 ($mouseX / $pet.RenderTransform.ScaleX) ($mouseY / $pet.RenderTransform.ScaleY)
        }
    } elseif ($state.Action) {
        $state.TypingAt = $now
        $progress = ($now - $state.Start) / $state.Duration
        if ($progress -ge .55 -and -not $state.Impact) {
            $progress = .55
            Show-InputLabel $state.Action $now ($state.Serial++)
            $state.Impact = $true
        }
        Show-TypingStroke $progress
        if ($progress -ge .49 -and $progress -le .72) {
            $cap = $caps[$state.Action.Label]
            if ($cap) {
                $state.Highlight = $cap
                $cap.Fill = $activeKey
            }
        }
    } elseif ($now - $state.TypingAt -lt 285) {
        $settle = ($now - $state.TypingAt - 145) / 140
        if ($state.ReadyFrame -eq 10) {
            Show-Sprite @(10, -1) @(0, 1) $settle
        } else {
            Show-Sprite @(1, 0, -1) @(0, .65, 1) $settle
        }
    } else {
        if ($state.AfterTypingPending -and ($now - $state.TypingAt) -ge 1050) {
            $state.AfterTypingPending = $false
            $state.AfterTypingStart = $now
            $state.Grooming = $state.NextGroom
            $state.NextGroom = -not $state.NextGroom
            $state.IdleFlickAt = $now + 13500
            $sequence.CaptureIdle($seatedPose.Image)
        }
        $restDuration = if ($state.Grooming) { 1430 } else { 1510 }
        if ($state.AfterTypingStart -ge 0 -and ($now - $state.AfterTypingStart) -lt $restDuration) {
            Show-AfterTyping (($now - $state.AfterTypingStart) / $restDuration)
        } else {
            $state.AfterTypingStart = -1
            if ($typing.IsChecked -and $now -ge $state.IdleFlickAt) {
                $state.IdleFlickStart = $now
                $state.IdleFlickAt = $now + 22000
                $sequence.CaptureIdle($seatedPose.Image)
            }
            if ($state.IdleFlickStart -ge 0 -and ($now - $state.IdleFlickStart) -lt 1680) {
                Show-IdleFlick (($now - $state.IdleFlickStart) / 1680)
            } else {
                $state.IdleFlickStart = -1
                $desired = $seatedPose.Image
                $cursor = $null
                if ($typing.IsChecked) {
                    $pointer = Get-DesktopPointer
                    if ($null -ne $pointer) { $cursor = $pet.RenderTransform.Inverse.Transform($pointer) }
                }
                Update-Gaze $seatedPose $cursor
            }
        }
    }
    $state.MouseShift = $shift
    $mouseNudge.X = $mouseX
    $mouseNudge.Y = $mouseY
    $mouseTilt.Angle = $mouseRestingAngle + 6 * $shift
    if ($pet.Source -ne $desired) { $pet.Source = $desired }
    $reachHit.Visibility = if ($reaching) { 'Visible' } else { 'Collapsed' }
    $seatedHit.Visibility = if ($reaching) { 'Collapsed' } else { 'Visible' }
})
$window.Add_SourceInitialized({
    $interop = [Windows.Interop.WindowInteropHelper]::new($window)
    $state.Feed = [Pudding.InputFeed]::new($interop.Handle)
    $state.Feed.KeySound = [Delegate]::CreateDelegate([Action], $sounds, 'PlayKey')
    $timer.Start()
})
$window.Add_Closed({
    $timer.Stop()
    if ($state.Feed) { $state.Feed.Dispose() }
    $sounds.Dispose()
})
[void]$window.ShowDialog()
