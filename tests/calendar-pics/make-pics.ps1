# Draws the made-up test pictures for the calendar cases (design 22a). Every name, course code and date is invented.
# Run: powershell -NoProfile -Command "& ([scriptblock]::Create([IO.File]::ReadAllText('make-pics.ps1',[Text.Encoding]::UTF8))) <outdir>"
param([string]$Out = $PSScriptRoot)
Add-Type -AssemblyName System.Drawing

function New-Pic([string]$name, [int]$w, [int]$h, [string]$back, [scriptblock]$draw) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
    $g.Clear([System.Drawing.ColorTranslator]::FromHtml($back))
    & $draw $g
    $g.Dispose()
    $bmp.Save((Join-Path $Out $name), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

function Text($g, [string]$s, [single]$x, [single]$y, [single]$size = 20, [string]$color = '#111111', [string]$font = 'Segoe UI', [switch]$bold) {
    $style = [System.Drawing.FontStyle]::Regular
    if ($bold) { $style = [System.Drawing.FontStyle]::Bold }
    $f = New-Object System.Drawing.Font $font, $size, $style, ([System.Drawing.GraphicsUnit]::Pixel)
    $b = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($color))
    $g.DrawString($s, $f, $b, $x, $y)
    $f.Dispose(); $b.Dispose()
}

# p1: one thing, two times (a class moved)
New-Pic 'p1_moved_en.png' 980 330 '#ffffff' {
    param($g)
    Text $g 'ABC123 Software Project' 30 24 28 -bold
    Text $g 'Notice: change of lecture time' 30 70 22
    Text $g 'The lecture on Tuesday, 15 December 2026, 10:00am-12:00pm' 30 124 22
    Text $g 'is postponed to Thursday, 17 December 2026, 2:00pm-4:00pm at DK2.' 30 160 22
    Text $g 'Please take note. Thank you.' 30 230 20 '#444444'
}

# p2: a timetable drawn as a table
New-Pic 'p2_timetable.png' 900 330 '#ffffff' {
    param($g)
    Text $g 'Week 12 timetable (14 - 18 December 2026)' 30 20 24 -bold
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::Gray), 1
    $cols = 30, 220, 420, 660, 870
    $rows = 80, 130, 180, 230, 280
    foreach ($y in $rows) { $g.DrawLine($pen, 30, $y, 870, $y) }
    foreach ($x in $cols) { $g.DrawLine($pen, $x, 80, $x, 280) }
    $cells = @(
        @('Day', 'Time', 'Course', 'Venue'),
        @('Mon 14 Dec', '09:00-10:00', 'ABC101 Lecture', 'DK1'),
        @('Wed 16 Dec', '14:00-16:00', 'ABC123 Lab', 'Lab 3'),
        @('Fri 18 Dec', '10:00-11:00', 'ABC205 Tutorial', 'BT2'))
    for ($r = 0; $r -lt 4; $r++) { for ($c = 0; $c -lt 4; $c++) {
        if ($r -eq 0) { Text $g $cells[$r][$c] ($cols[$c] + 10) ($rows[$r] + 12) 20 -bold } else { Text $g $cells[$r][$c] ($cols[$c] + 10) ($rows[$r] + 12) 20 }
    } }
    $pen.Dispose()
}

# p3: a Chinese notice
New-Pic 'p3_notice_zh.png' 860 330 '#ffffff' {
    param($g)
    Text $g '关于期中小测的通知' 30 24 28 '#111111' 'Microsoft YaHei' -bold
    Text $g '课程：ABC123 软件工程' 30 84 22 '#111111' 'Microsoft YaHei'
    Text $g '时间：2026年12月16日（周三）下午2:00–3:30' 30 124 22 '#111111' 'Microsoft YaHei'
    Text $g '地点：DK1' 30 164 22 '#111111' 'Microsoft YaHei'
    Text $g '请带学生证，提前十分钟到。' 30 224 20 '#444444' 'Microsoft YaHei'
}

# p4: Chinese and English mixed, a slash date
New-Pic 'p4_mixed.png' 860 300 '#ffffff' {
    param($g)
    Text $g 'ABC123 小组展示 Group Presentation' 30 24 26 '#111111' 'Microsoft YaHei' -bold
    Text $g '日期 Date: 18/12/2026 (Friday)' 30 84 22 '#111111' 'Microsoft YaHei'
    Text $g '时间 Time: 2.00pm - 4.00pm' 30 124 22 '#111111' 'Microsoft YaHei'
    Text $g '地点 Venue: Room 108' 30 164 22 '#111111' 'Microsoft YaHei'
    Text $g '每组 15 分钟。Each group has 15 minutes.' 30 224 20 '#444444' 'Microsoft YaHei'
}

# p5: a phone screenshot of a chat (tall, small type, a status-bar clock and message times that are not the event)
New-Pic 'p5_phone_chat.png' 540 900 '#ece5dd' {
    param($g)
    $g.FillRectangle([System.Drawing.Brushes]::White, 0, 0, 540, 40)
    Text $g '9:41' 20 10 16 -bold
    Text $g '5G  87%' 440 10 15
    $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml('#075e54'))), 0, 40, 540, 60)
    Text $g 'ABC123 Class Group' 20 56 20 '#ffffff' -bold
    $white = [System.Drawing.Brushes]::White
    $g.FillRectangle($white, 20, 130, 440, 120)
    Text $g 'Dr Lim' 32 138 14 '#1a73e8' -bold
    Text $g 'Reminder: Quiz 2 will be on Tue 15 Dec,' 32 162 16
    Text $g '10am at DK1. Bring your calculator.' 32 186 16
    Text $g '21:03' 410 222 12 '#777777'
    $g.FillRectangle($white, 20, 270, 440, 120)
    Text $g 'Dr Lim' 32 278 14 '#1a73e8' -bold
    Text $g 'Also the group presentation is on' 32 302 16
    Text $g 'Fri 18 Dec, 2-4pm, Room 108.' 32 326 16
    Text $g '21:04' 410 362 12 '#777777'
    $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml('#dcf8c6'))), 240, 410, 280, 60)
    Text $g 'Noted, thanks Dr.' 252 422 16
    Text $g '21:10' 470 446 12 '#777777'
}

# p6: small type, low contrast
New-Pic 'p6_small_faint.png' 700 160 '#e6e6e6' {
    param($g)
    Text $g 'ABC123 replacement class' 20 20 13 '#8a8a8a'
    Text $g 'Thursday, 17 December 2026, 8.00pm-9.00pm, online (link in e-learning).' 20 50 12 '#8a8a8a'
    Text $g 'Attendance will be taken.' 20 80 12 '#8a8a8a'
}

# p7: no date at all (a slide of notes)
New-Pic 'p7_no_date.png' 760 240 '#ffffff' {
    param($g)
    Text $g 'Chapter 3: Requirements' 30 24 28 -bold
    Text $g '- Functional and non-functional requirements' 30 84 22
    Text $g '- Use cases describe what the user does' 30 124 22
    Text $g '- Keep each requirement testable' 30 164 22
}
"done: $Out"
