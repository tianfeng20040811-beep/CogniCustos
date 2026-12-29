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
# p8 (C06, 22a C18): a clock time with no am, pm or 上午 / 下午
New-Pic 'p8_bare_time.png' 760 200 '#ffffff' {
    param($g)
    Text $g 'ABC123 group discussion' 30 24 26 -bold
    Text $g 'Friday, 18 December 2026, 3:00' 30 80 22
    Text $g 'Room DK1' 30 120 22
}

# p9 (C06, 22a C09): the weekday does not match the date (17 December 2026 is a Thursday)
New-Pic 'p9_weekday_clash.png' 760 200 '#ffffff' {
    param($g)
    Text $g 'ABC221 lab test' 30 24 26 -bold
    Text $g 'Fri 17 Dec 2026, 9:00am-10:00am' 30 80 22
    Text $g 'Lab 2' 30 120 22
}

# p10 (C06, 22a C10): day first, with the weekday (5 June 2027 is a Saturday)
New-Pic 'p10_day_first.png' 760 200 '#ffffff' {
    param($g)
    Text $g 'XYZ110 field trip' 30 24 26 -bold
    Text $g '05/06/2027 Sat, 8:00am-5:00pm' 30 80 22
    Text $g 'Meet at the main gate.' 30 120 22
}

# p11 (C06, 22a C11): a date and no clock time
New-Pic 'p11_date_only.png' 760 200 '#ffffff' {
    param($g)
    Text $g 'ABC221 Assignment 2' 30 24 26 -bold
    Text $g 'Submit report by 20 Dec 2026.' 30 80 22
    Text $g 'Late work loses ten marks a day.' 30 120 22
}

# p12 (C06, 22a C17): a week heading over one item
New-Pic 'p12_week_heading.png' 760 200 '#ffffff' {
    param($g)
    Text $g 'Week 13: 14 December - 20 December' 30 24 26 -bold
    Text $g 'ABC123 consultation' 30 80 22
    Text $g 'Wed 16 Dec 2026, 3:00pm-4:00pm, DK3' 30 120 22
}

# p13 (C06, 22a C13): one item past, one to come (today 10 December 2026)
New-Pic 'p13_past_and_future.png' 760 200 '#ffffff' {
    param($g)
    Text $g 'ABC123 quizzes' 30 24 26 -bold
    Text $g 'Quiz 1: Tue 8 Dec 2026, 10:00am-11:00am, DK1' 30 80 22
    Text $g 'Quiz 3: Tue 22 Dec 2026, 10:00am-11:00am, DK1' 30 120 22
}

# p14 (C06, 22a C14): only a past item
New-Pic 'p14_past_only.png' 760 160 '#ffffff' {
    param($g)
    Text $g 'ABC123 Quiz 1' 30 24 26 -bold
    Text $g 'Tue 8 Dec 2026, 10:00am-11:00am, DK1' 30 80 22
}

# p15 (C06, 22a C08): one course at two times, no words saying it moved
New-Pic 'p15_two_times.png' 760 200 '#ffffff' {
    param($g)
    Text $g 'ABC123 tutorial' 30 24 26 -bold
    Text $g 'Tue 15 Dec 2026, 10:00am-11:00am, DK1' 30 80 22
    Text $g 'Thu 17 Dec 2026, 2:00pm-3:00pm, DK1' 30 120 22
}

# pv10 (line A, V10): one item to come and one already past (today 16 December 2026)
New-Pic 'pv10_two_items.png' 860 140 '#ffffff' {
    param($g)
    Text $g 'ABC123 Group presentation: Fri 18 Dec 2026, 2:00pm-4:00pm, DK2' 30 30 22
    Text $g 'ABC123 Quiz 2: Tue 15 Dec 2026, 10:00am-11:00am, DK1' 30 80 22
}

# pv10b (line A, V10): the same two and one more to come
New-Pic 'pv10b_three_items.png' 860 190 '#ffffff' {
    param($g)
    Text $g 'ABC123 Group presentation: Fri 18 Dec 2026, 2:00pm-4:00pm, DK2' 30 30 22
    Text $g 'ABC123 Quiz 2: Tue 15 Dec 2026, 10:00am-11:00am, DK1' 30 80 22
    Text $g 'ABC123 Quiz 3: Tue 22 Dec 2026, 10:00am-11:00am, DK1' 30 130 22
}

# pv14 (line A, V14): one item to come
New-Pic 'pv14_one_item.png' 860 90 '#ffffff' {
    param($g)
    Text $g 'ABC123 Group presentation: Fri 18 Dec 2026, 2:00pm-4:00pm, DK2' 30 30 22
}

# pv57 (line A, C06 ruling 4): two items with a date and no time
New-Pic 'pv57_dates_only.png' 760 130 '#ffffff' {
    param($g)
    Text $g 'ABC221 Assignment 3 report due: Fri 18 Dec 2026' 30 30 22
    Text $g 'ABC221 Lab journal due: Mon 21 Dec 2026' 30 80 22
}

# pv58 (line A, C06 ruling 4): one item as it stands, one at 3:00 with no am or pm, one whose date and weekday disagree
New-Pic 'pv58_mixed_three.png' 860 190 '#ffffff' {
    param($g)
    Text $g 'ABC123 Lab 4: Mon 14 Dec 2026, 10:00am-12:00pm, Lab 2' 30 30 22
    Text $g 'ABC123 Group meeting: Tue 15 Dec 2026, 3:00, DK1' 30 80 22
    Text $g 'ABC123 Project talk: Fri 17 Dec 2026, 2:00pm-3:00pm, DK2' 30 130 22
}

# pv59 (line A, C06 ruling 4): two items whose dates and weekdays disagree
New-Pic 'pv59_weekdays_off.png' 760 130 '#ffffff' {
    param($g)
    Text $g 'XYZ110 Field visit 1: Fri 17 Dec 2026, 9:00am-12:00pm' 30 30 22
    Text $g 'XYZ110 Field visit 2: Mon 22 Dec 2026, 9:00am-12:00pm' 30 80 22
}

# pv60 (line A, C06 ruling 5): a numeric date whose weekday fits neither order
New-Pic 'pv60_numeric_clash.png' 760 80 '#ffffff' {
    param($g)
    Text $g 'ABC123 Quiz 3: Fri 17/12/2026, 10:00am-11:00am, DK1' 30 25 22
}

# pv61 (line A, C06 ruling 5): that item and one whose numeric date fits
New-Pic 'pv61_numeric_two.png' 760 130 '#ffffff' {
    param($g)
    Text $g 'ABC123 Quiz 3: Fri 17/12/2026, 10:00am-11:00am, DK1' 30 30 22
    Text $g 'ABC123 Lab 5: Mon 21/12/2026, 2:00pm-4:00pm, Lab 2' 30 80 22
}

# pv62 (line A, C06 ruling 5): only month/day fits the weekday
New-Pic 'pv62_month_first.png' 760 80 '#ffffff' {
    param($g)
    Text $g 'ABC123 Tutorial 5: Thu 12/10/2026, 2:00pm-3:00pm, DK3' 30 25 22
}

# design 48, 4-9: screenshots of chats on a phone. A row: @('t', time in the middle), @('n', a name), @('b', a bubble), @('m', the student's own bubble);
# a bubble's third part is the clock in its corner. The words are fixture pm1 to pm14's
function New-Chat([string]$name, [string]$title, [object[]]$rows, [string]$phone = '10:21') {
    $h = 190
    foreach ($r in $rows) { $h += @{ t = 62; n = 34; b = 92; m = 92 }[$r[0]] }
    New-Pic $name 720 $h '#ededed' {
        param($g)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $font = 'Microsoft YaHei'
        Text $g $phone 40 14 22 '#111111' $font
        Text $g '5G' 600 14 20 '#111111' $font
        $wide = $g.MeasureString($title, (New-Object System.Drawing.Font $font, 26, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel))).Width
        Text $g $title ((720 - $wide) / 2) 66 26 '#111111' $font -bold
        $y = 130
        foreach ($r in $rows) {
            $f = New-Object System.Drawing.Font $font, 26, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
            $small = New-Object System.Drawing.Font $font, 19, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
            switch ($r[0]) {
                't' { Text $g $r[1] ((720 - $g.MeasureString($r[1], $small).Width) / 2) ($y + 16) 19 '#8a8a8a' $font; $y += 62 }
                'n' { Text $g $r[1] 100 ($y + 6) 19 '#8a8a8a' $font; $y += 34 }
                default {
                    $mine = $r[0] -eq 'm'
                    $w = $g.MeasureString($r[1], $f).Width + 40
                    if ($r.Count -gt 2) { $w += 110 }
                    $x = 96; $face = '#7aa7d9'; $fill = '#ffffff'; $at = 24
                    if ($mine) { $x = 624 - $w; $face = '#d9a77a'; $fill = '#95ec69'; $at = 636 }
                    $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($face))
                    $g.FillRectangle($brush, $at, ($y + 6), 60, 60)
                    $brush.Dispose()
                    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
                    $path.AddArc($x, ($y + 4), 16, 16, 180, 90); $path.AddArc(($x + $w - 16), ($y + 4), 16, 16, 270, 90)
                    $path.AddArc(($x + $w - 16), ($y + 56), 16, 16, 0, 90); $path.AddArc($x, ($y + 56), 16, 16, 90, 90); $path.CloseFigure()
                    $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($fill))
                    $g.FillPath($brush, $path)
                    $brush.Dispose(); $path.Dispose()
                    Text $g $r[1] ($x + 18) ($y + 20) 26 '#111111' $font
                    if ($r.Count -gt 2) { Text $g $r[2] ($x + $w - 106) ($y + 42) 17 '#8a8a8a' $font }
                    $y += 92
                }
            }
            $f.Dispose(); $small.Dispose()
        }
    }
}

New-Chat 'pm1_dated_zh.png' 'ABC123 课程群' @(@('t', '12月9日 14:32'), @('n', '陈老师'), @('b', '同学们，明天下午3点在 DK2 补课，请带电脑。'), @('m', '收到'))
New-Chat 'pm2_dated_en.png' 'ABC205 Project Team' @(@('t', 'Tue, Dec 8 at 2:31 PM'), @('n', 'Dr Lim'), @('b', 'The lab on Friday is 4pm-6pm in Lab 3.'), @('m', 'OK, thanks'))
New-Chat 'pm3_two_days_zh.png' '软件工程小组' @(@('t', '12月3日 21:14'), @('n', '阿明'), @('b', '周五下午2点小组讨论，DK1'), @('m', '好的'), @('t', '12月10日 08:22'), @('n', '小雨'), @('b', '后天上午10点组会，线上开'), @('m', '收到'))
New-Chat 'pm4_dated_long_en.png' 'XYZ110 Tutorial Group' @(@('t', '8 December 2026, 9:41 PM'), @('n', 'Tutor'), @('b', 'Reminder: quiz the day after tomorrow,'), @('b', '2pm-3pm, BT2'))
New-Chat 'pm5_yesterday_zh.png' '学习小组' @(@('t', '昨天 14:30'), @('n', '阿明'), @('b', '明天下午3点小组讨论，图书馆二楼'), @('m', '可以'))
New-Chat 'pm6_weekday_zh.png' 'ABC221 通知群' @(@('t', '星期二 09:10'), @('n', '助教'), @('b', '后天上午10点到11点答疑，DK3'))
New-Chat 'pm7_yesterday_en.png' 'ABC205 Project Team' @(@('t', 'Yesterday'), @('b', 'Submit the draft tomorrow at 5pm', '2:31 PM'), @('m', 'Will do', '2:33 PM'))
New-Chat 'pm8_no_time_zh.png' '陈老师' @(@('b', '明天上午9点实验课，地点 Lab 3'), @('m', '收到'))
New-Chat 'pm9_no_time_en.png' 'Dr Tan' @(@('b', 'Class test this Friday 10am-11am, DK1'), @('m', 'Thank you!'))
New-Chat 'pm10_no_time_two_zh.png' '小雨' @(@('b', '小组展示后天下午2点到4点，DK2'), @('b', '记得带U盘'))
New-Chat 'pm11_day_and_weekday_zh.png' 'ABC123 课程群' @(@('t', '12月8日 14:32'), @('n', '陈老师'), @('b', '明天（周五）下午3点补课，DK2'))
New-Chat 'pm12_row_clash_zh.png' 'ABC123 课程群' @(@('t', '12月8日 星期四 14:32'), @('n', '陈老师'), @('b', '明天下午3点补课，DK2'))
New-Chat 'pm13_two_rows_zh.png' '学习小组' @(@('t', '昨天 14:30'), @('n', '阿明'), @('b', '明天下午3点小组讨论，图书馆二楼'), @('t', '09:12'), @('n', '小雨'), @('b', '周六上午10点去实验室'))
New-Chat 'pm14_own_date_zh.png' 'ABC123 课程群' @(@('t', '12月9日 14:32'), @('n', '陈老师'), @('b', '12月18日下午3点补课，DK2'))

"done: $Out"
