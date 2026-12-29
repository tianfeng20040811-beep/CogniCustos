using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// What students ask about the program itself, again and again, and what the guide does not say in one sentence (12-28): does it sync with the phone, does it send the message, can the confirming be turned off,
// where are the finished tasks, does it remind when the computer is off. A model that reads a page says "the guide does not say this" or, the small one, makes something up; these are told by the program, each with its page.

/// <summary>Plain facts about the program, found by the words of the question.</summary>
internal static class AppFacts
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <param name="Asks">The words that ask for it.</param>
    /// <param name="After">The page a short follow-up leans on ("even the files i add?"); null when the sentence says all itself.</param>
    internal sealed record Fact(string Id, Regex Asks, string? After, string Page, Func<string> Says);

    private static Regex R(string pattern) => new(pattern, Loose);

    private static string Phone() => PromptLanguage.A(
        "不会自动同步：这个程序只在这台电脑上用。要在手机上看，就把日历导出成一份 .ics 文件放到手机里；之后改了日程，要再导一次。",
        "It does not sync by itself: the program works on this computer only. To have your calendar on the phone, export it as an .ics file and open that file on the phone; after later changes, export it again.",
        "Ia tidak disegerakkan secara automatik: program ini hanya berfungsi pada komputer ini. Untuk melihat kalendar pada telefon, eksport kalendar sebagai fail .ics dan buka fail itu pada telefon; selepas perubahan, eksport semula.");

    private static string Sent() => PromptLanguage.A(
        "没有配云端模型时，什么都不往外发：日历、任务、文件和模型都在这台电脑上。配了云端模型时，发出去之前会先检查，里面有学号、邮箱、电话会先问你。",
        "Without a cloud model nothing is sent: your calendar, tasks, files and the model are all on this computer. If you add a cloud model, everything is checked before it goes out, and you are asked first when it holds a student number, an e-mail address or a phone number.",
        "Tanpa model awan, tiada apa-apa yang dihantar: kalendar, tugas, fail dan model semuanya berada pada komputer ini. Jika anda menambah model awan, semuanya diperiksa sebelum dihantar, dan anda ditanya dahulu jika ada nombor pelajar, alamat e-mel atau nombor telefon.");

    internal static readonly Fact[] All =
    [
        // the remarks of ten students who tried 1.0.22 (12-28): how to begin, the mail of a lecturer, references in APA
        new("begin", R(@"(?:新手|入门|初学者|上手|使用|操作)(?:的)?(?:教程|教学|指南|引导|手册)|(?:教程|说明书|使用手册|使用说明)(?:在哪|在哪里|有(?:没有|吗))|有(?:没有)?(?:教程|说明书|使用说明)(?!里|上|中|写)|\b(?:beginners?['’]?s?|getting[\s-]+started|starter|step[\s-]by[\s-]step|user)\s+(?:guides?|tutorials?|manuals?|instructions?)\b|\b(?:tutorials?|guides?|manuals?|instructions?)\s+(?:for\s+(?:beginners?|new\s+users?|newbies|first[\s-]time\s+users?|this\s+(?:app|program)|the\s+(?:app|program))|on\s+how\s+to\s+use)\b"), null, "start", () => PromptLanguage.A(
            "有。点左下角的「帮助」，里面是一页一页的使用说明，先看《这个程序能做什么》。想马上试，就跟我说一件事，比如「明天下午三点小组会」，再点「确认」。",
            "Yes. Click Help at the bottom left: there is a short page for each function, and \"What this app does\" is the one to read first. To try it right away, tell me one thing, for example \"group meeting tomorrow at 3pm\", and click \"Confirm\".",
            "Ada. Klik Bantuan di bahagian bawah kiri: ada satu halaman pendek bagi setiap fungsi; mulakan dengan halaman tentang apa yang boleh dilakukan oleh program ini. Untuk terus mencuba, beritahu saya satu perkara, contohnya \"mesyuarat kumpulan esok pukul 3 petang\", kemudian sahkan kad itu.")),
        // what a teacher asks of the program itself (12-29): each got a page of the guide, and the 4B said "Yes" to the first
        new("mailout", R(@"^\W*(?:(?:hey|so|and|also|but|ok(?:ay)?)[,\s]+)*(?:can|could|do|does|will|would)\s+(?:you|u|it|this|the\s+(?:app|program|assistant))\s+(?:also\s+|really\s+|actually\s+|even\s+)*(?:send|reply\s+to|answer|forward|write\s+and\s+send)\s+(?:out\s+)?(?:(?:an?|my|any|the|these|those|some)\s+)?(?:e-?mails?|mails?|messages?|texts?)(?:\s+(?:for\s+me|to\s+(?:people|others?|someone|anyone|anybody|my\s+(?:lecturers?|teachers?|friends?|classmates?|group(?:\s*mates?)?))|by\s+(?:yourself|itself)|automatically|on\s+its\s+own|too|as\s+well|from\s+here))*\W*$"
            + @"|^\W*(?:那|请问|你|它|程序|助手|这个程序|这个软件|[，,\s])*(?:能不能|可不可以|能|可以|会不会|会)(?:直接|自动|自己)?(?:帮我|替我|给我)?(?:直接|自动)?(?:发|回|寄|发送|回复|转发)(?:一?封|个)?(?:邮件|信|电邮|邮箱|消息|短信)(?:出去|给(?:别人|老师|同学|大家))?(?:吗|么|不|嘛|呢|啊)?\W*$|\bboleh(?:kah)?\b.{0,24}\b(?:hantar|balas)\b.{0,10}\b(?:e-?mel|mel|mesej)\b"), null, "mail", () =>
            PromptLanguage.A(
            "不能。程序只读邮件，从不往外发。我可以帮你写好内容，你看过以后自己复制了去发。",
            "No. The program only reads mail and never sends any. I can write the words for you: read them, then copy them and send them yourself.",
            "Tidak. Program ini hanya membaca mel dan tidak pernah menghantar apa-apa. Saya boleh menulis isinya untuk anda: baca dahulu, kemudian salin dan hantar sendiri.")),
        new("model", R(@"^(?!.*\b(?:how|where|change|switch|choose|should|best|recommend|better|download|install|need|bigger|smaller)\b)(?!.*(?:怎么|如何|哪里|换|切换|选|下载|安装|推荐|更好|哪个好|应该|大一点|小一点))(?:.*\b(?:which|what)\s+(?:(?:ai|language|local)\s+)*(?:model|llm|ai)\s+(?:are\s+(?:you|u)|is\s+(?:this|it|that|being\s+used|in\s+use|used|running|behind)|do\s+(?:you|u)|does\s+(?:it|this|the)|runs?|answers)\b.*|.*\bwhat\s+(?:are\s+you|is\s+(?:this|it))\s+(?:based|built|running)\s+on\b.*|.*\bare\s+you\s+(?:chat\s*gpt|gpt|claude|gemini|deepseek|qwen)\b.*|.*(?:用|是|跑)(?:的)?(?:是)?(?:什么|哪个|哪种|啥)(?:大|语言|\s*AI\s*)?模型.*|.*(?:什么|哪个)(?:大|语言|\s*AI\s*)?模型(?:在)?(?:回答|跑|运行).*|.*你是(?:不是)?\s*(?:chat\s*gpt|gpt|通义|千问|文心|豆包|kimi|deepseek).*|.*\bmodel\s+(?:apa|mana)\b.*|.*\bapa(?:kah)?\s+model\b.*)$"), null, "models", () => PromptLanguage.A(
            "现在用的是 {model}。想换，在「设置」›「模型配置」里选。", "The model in use is {model}. To choose another one, go to Settings › Model configuration.", "Model yang digunakan ialah {model}. Untuk memilih yang lain, pergi ke Tetapan › Konfigurasi model.")),
        new("others", R(@"\b(?:different|differ|difference|better|compared?|comparison|versus|vs|instead\s+of|why\s+not|unlike|advantages?)\b.{0,40}\b(?:chat\s*gpt|gpt|claude|gemini|copilot|deepseek|other\s+(?:ai|chatbots?|assistants?))\b|\b(?:chat\s*gpt|gpt|gemini|copilot|claude|deepseek)\b.{0,40}\b(?:different|difference|better|instead|versus|vs)\b"
            + @"|(?:和|跟|与|比|同)\s*(?:chat\s*gpt|gpt|豆包|kimi|文心一言|deepseek|通义|(?:别的|其他)\s*(?:AI|人工智能|助手)).{0,12}(?:区别|不同|不一样|差别|差在哪|强|好|优势)|(?:为什么|为啥|干嘛)不(?:直接)?用\s*(?:chat\s*gpt|gpt|豆包|kimi|deepseek)|\b(?:beza|berbeza|perbezaan|lebih\s+baik)\b.{0,30}\b(?:chat\s*gpt|gpt|gemini)\b"), null, "start", () => PromptLanguage.A(
            "ChatGPT 是网上的通用助手。这个程序在你自己的电脑上用，看得到你的日历、任务、课程资料和读过的邮件。日期和分数由程序按规则算，回答会写明出自哪一页，新的安排等你点「确认」才写进去。",
            "ChatGPT is a general assistant on the internet. This program works on your own computer with your calendar, tasks, course files and the mail it has read. It works out dates and marks by rules, shows the page an answer comes from, and writes nothing new before you confirm it.",
            "ChatGPT ialah pembantu umum di Internet. Program ini berfungsi pada komputer anda sendiri dengan kalendar, tugas, fail kursus dan mel yang telah dibacanya. Tarikh dan markah dikira dengan peraturan, jawapan menunjukkan halaman sumbernya, dan perkara baharu hanya ditulis selepas anda mengesahkannya.")),
        new("offline", R(@"^(?!.*\b(?:how|where|why|when|which)\b)(?!.*(?:怎么|哪里|为什么))(?:(?=.*\b(?:you|u|it|this|app|program)\b).*\b(?:need|requires?|works?|runs?|used?|using)\b.{0,30}\b(?:internet|wi-?fi|online|offline)\b.*|.*(?:没有?网(?:络)?|断网|离线|不联网|不上网).{0,8}(?:能|可以|还能|也能).{0,6}(?:用|跑|工作)?.*|.*(?:要|需要|必须|用不用|要不要)(?:一直)?(?:联网|上网|有网(?:络)?|网络).*|.*(?:能|可以)(?:不能)?(?:离线|断网|不联网|没网)(?:用|使用|跑)?.*|.*\b(?:perlu(?:kan)?|tanpa)\b.{0,12}\binternet\b.*)$"), null, "privacy", () => PromptLanguage.A(
            "不联网也能用：日历、任务、资料和内置模型都在这台电脑上。只有这几样要联网：在线模型、读网页和门户、从邮箱服务器收信、下载模型和更新。",
            "It works without internet: your calendar, tasks, files and the built-in model are all on this computer. Only these need it: online models, reading web pages and the portal, fetching mail from a mail server, and downloading models or updates.",
            "Ia berfungsi tanpa Internet: kalendar, tugas, fail dan model terbina dalam semuanya berada pada komputer ini. Hanya perkara ini memerlukannya: model dalam talian, membaca laman web dan portal, mengambil mel daripada pelayan mel, serta memuat turun model atau kemas kini.")),
        new("itself", R(@"^\W*(?:(?:hey|hi|hello|so|and|but)[,\s]+)*(?:who|what)\s+(?:are\s+(?:you|u)|r\s+u)(?:\s+(?:exactly|really|called))?\W*$|^\W*(?:(?:hey|hi|so|and|but)[,\s]+)*who\s+(?:made|built|created|developed|designed|wrote|programmed)\s+(?:you|u|this|it|the\s+(?:app|program|assistant)|this\s+(?:app|program|thing)|cogni\s*custos)\W*$"
            + @"|^\W*(?:请问|那|你好|嗨|[，,\s])*(?:你是谁|你是什么|你是啥|(?:你|这个程序|这个软件|程序)是谁(?:做|开发|写|设计|造|弄)(?:出来)?的|谁(?:做|开发|写|设计|造)(?:出来)?(?:了|的)?(?:你|这个程序|这个软件|它))(?:呀|啊|呢)?\W*$|^\W*siapa(?:kah)?\s+(?:awak|anda|kamu)\W*$|^\W*siapa(?:kah)?\s+(?:yang\s+)?(?:buat|cipta|bina|membuat|mencipta|membina|membangunkan)\b.*$"), null, "start", () =>
            PromptLanguage.A(
            "我是 CogniCustos，在你自己的电脑上帮你安排学习，是一个学生项目。日期、任务和分数由程序按你自己的资料算；长一点的讲解由语言模型写，现在用的是 {model}。",
            "I am CogniCustos, a study assistant on your own computer, made as a student project. Dates, tasks and marks are worked out by the program from your own data; longer explanations are written by a language model, now {model}.",
            "Saya CogniCustos, pembantu belajar pada komputer anda sendiri, sebuah projek pelajar. Tarikh, tugas dan markah dikira oleh program daripada data anda sendiri; penerangan yang lebih panjang ditulis oleh model bahasa, kini {model}.")),
        new("senders", R(@"^(?!.*(?:怎么|如何|怎样|哪里|在哪|\bhow\b|\bwhere\b))(?:.*?(?:老师|讲师|导师|教授|重要)[^，,。]{0,8}(?:邮件|信)[^，,。]{0,8}(?:能|可以|会)[^，,。]{0,8}(?:标|突出|单独|分开|优先|置顶|高亮)|.*?(?:能|可以|会|有没有办法).{0,8}(?:标出|标出来|标记|标注|突出|单独|分开|优先|置顶|高亮).{0,14}(?:老师|讲师|导师|教授|重要).{0,6}(?:邮件|邮箱|信)|(?:能|可以|会|有没有办法).{0,10}(?:老师|讲师|导师|教授|重要).{0,8}(?:邮件|信).{0,8}(?:标出|标记|标注|突出|单独|分开|优先|置顶|高亮)|.*?\b(?:can|could|does|will|is\s+there|do)\b.{0,24}\b(?:mark|flag|highlight|star|pin|label|prioriti[sz]e|separate)\w*\b.{0,30}\b(?:(?:e-?)?mail(?:s)?|messages?)\b.{0,30}\b(?:lecturers?|teachers?|professors?|profs?|supervisors?|tutors?|important)\b|.*?\b(?:can|could|does|will|is\s+there|do)\b.{0,24}\b(?:mark|flag|highlight|star|pin|label|prioriti[sz]e|separate)\w*\b.{0,24}\b(?:lecturers?|teachers?|professors?|profs?|supervisors?|tutors?|important)\b.{0,20}\b(?:(?:e-?)?mail(?:s)?|messages?)\b)"), null, "mail-senders", () => PromptLanguage.A(
            "能。把老师加进「重要发件人」（在「设置」›「邮件读取」里）：他们的邮件每一封都读，写一句摘要，卡片上会标「重要发件人」。",
            "Yes. Add your lecturers to Important senders, under Settings › Mail reading. Their mail is always read and summed up in one sentence, and the card made from it is marked \"Important sender\".",
            "Boleh. Tambahkan pensyarah anda dalam senarai \"Pengirim penting\" pada tetapan pembacaan mel. Mel mereka sentiasa dibaca dan diringkaskan dalam satu ayat, dan kadnya ditandakan \"Pengirim penting\".")),
        new("apa", R(@"^(?!.*\b(?:19|20)\d\d\b)(?:.*(?:参考文献|引用|文献|引文|书目).{0,16}(?<![A-Za-z])(?:APA|MLA|IEEE|Harvard|Chicago)(?![A-Za-z]).*|.*(?<![A-Za-z])(?:APA|MLA|IEEE|Harvard|Chicago)(?![A-Za-z]).{0,16}(?:参考文献|引用|文献|引文|书目|格式|样式).*|.*\b(?:references?|citations?|cite|bibliograph\w*|works\s+cited)\b.{0,40}(?<![A-Za-z])(?:APA|MLA|IEEE|Harvard|Chicago)(?![A-Za-z]).*|.*(?<![A-Za-z])(?:APA|MLA|IEEE|Harvard|Chicago)(?![A-Za-z]).{0,24}\b(?:references?|citations?|cite|bibliograph\w*|format|style)\b.*)$"), null, string.Empty, () => PromptLanguage.A(
            "这里没有专门排参考文献的功能，让小模型来排，格式容易出错。Word 里有现成的：在「引用」里把样式选成 APA 或你要的那一种，把来源填进去，它会自动排好。",
            "There is nothing here made for references, and a small model easily gets the format wrong. Word can do it: on the References tab choose APA or the style you need, add your sources, and it writes the list.",
            "Tiada fungsi khas untuk rujukan di sini, dan model kecil mudah tersilap formatnya. Word boleh melakukannya: pada tab References, pilih APA atau gaya yang anda perlukan, tambah sumber anda, dan senarainya dibuat secara automatik.")),
        new("sync", R(@"\bsync\w*\b.{0,40}\b(?:phone|mobile|i?pad|tablet|google|outlook|iphone|android|watch|devices?|laptop)\b|\b(?:phone|mobile|tablet|google\s+calendar|outlook)\b.{0,30}\bsync|\bdoes\s+(?:it|this)\s+sync\b|同步.{0,8}(?:手机|平板|谷歌|苹果|设备|别的)|(?:手机|平板|谷歌日历).{0,10}同步|(?:能|会|可以)(?:自动)?同步(?:吗|么|不|嘛)"), null, "phone-calendar", Phone),
        new("sync", R(@"\b(?:outside|on\s+the\s+go|away\s+from\s+(?:my|the)\s+(?:laptop|computer|pc|desk))\b|出门|在外面|不在电脑(?:旁|前|边)"), "phone-calendar|move-computer", "phone-calendar", Phone),
        new("share", R(@"\bshare\b.{0,24}\bcalendar\b|\bcalendar\b.{0,24}\b(?:shared?|sharing)\b|(?:共享|分享).{0,6}(?:日历|日程|课表)|(?:日历|日程|课表).{0,8}(?:共享|分享)(?:给|吗|出去)?"), null, "phone-calendar", () => PromptLanguage.A(
            "程序里不能共享日历。可以导出一份 .ics 文件发给对方，对方在自己的手机或电脑上打开。",
            "A calendar can't be shared inside the program. You can export an .ics file and send it to them; they open it on their own phone or computer.",
            "Kalendar tidak boleh dikongsi dalam program ini. Anda boleh mengeksport fail .ics dan menghantarnya kepada mereka; mereka membukanya pada telefon atau komputer sendiri.")),
        new("sends", R(@"(?:写好|写完|弄好|改好)(?:了|以后|之后)?.{0,4}(?:会|是不是|能|可以).{0,8}(?:发|寄)|(?:会|能|可以)(?:不会)?(?:直接|自动|自己)(?:就)?(?:帮我)?(?:发|寄)(?:出去|给|掉|送)?|\b(?:does|will|do|can|would)\s+(?:it|you|this|the\s+(?:app|program))\s+(?:(?:actually|just|automatically|directly|really|also)\s+)*send\s+(?:it|them|that|this|the\s+(?:message|text|mail|email))\b(?:\s+(?:for\s+me|itself|by\s+itself|automatically|directly|right\s+away))?\s*\??\s*$|\bis\s+it\s+sent\s+(?:automatically|by\s+itself|right\s+away)\b"), null, "", () => PromptLanguage.A(
            "不会。我只写草稿，发不出去：你看过以后，自己复制了再发。", "No. I only write the draft and can't send anything: read it, then copy it and send it yourself.", "Tidak. Saya hanya menulis draf dan tidak boleh menghantar apa-apa: baca dahulu, kemudian salin dan hantar sendiri.")),
        new("confirm", R(@"(?:不用|不要|关掉?|取消|跳过|省掉|免去|少)(?:每次|老是)?(?:都|再)?(?:点|按|去)?(?:这个|这一步)?确认(?!了)(?=.{0,6}(?:吗|么|不|嘛|？|\?|$))|确认.{0,6}(?:关掉|关了|跳过|省掉|去掉)|\b(?:skip|turn\s+off|disable|stop|switch\s+off|get\s+rid\s+of)\b.{0,24}\bconfirm\w*|\bwithout\s+(?:me\s+)?(?:(?:having\s+to|to)\s+)?confirm\w*|\bdo\s+i\s+(?:always\s+)?have\s+to\s+confirm\b|\bconfirm\w*\b.{0,16}\b(?:every\s+(?:single\s+)?time|off)\b"), null, "confirm", () => PromptLanguage.A(
            $"这一步关不掉：新加的东西都等你点「{InterfaceNames.Confirm}」才写进日历和任务，免得记错。你自己说要改时间的不用确认，当场就改，改错了能撤销。",
            $"That step can't be turned off: anything new waits for your \"{InterfaceNames.Confirm}\" before it goes into the calendar or the tasks. When you ask to move something yourself, it is moved at once, and you can undo it.",
            $"Langkah itu tidak boleh dimatikan: perkara baharu menunggu anda menekan \"{InterfaceNames.Confirm}\" sebelum ditulis ke dalam kalendar atau tugas. Jika anda sendiri minta masa diubah, ia diubah serta-merta dan boleh dibuat asal.")),
        new("finished", R(@"\bwhere\b.{0,30}\b(?:finished|completed|done|ticked(?:\s+off)?)\b(?!\s+button)(?:\s+(?:ones?|tasks?|things|stuff|items))?|\b(?:finished|completed|ticked(?:\s+off)?)\s+(?:ones?|tasks?|things|stuff|items)\b.{0,16}\b(?:go|show|see|find)\b|(?:做完|完成|勾掉|打勾|标完成)(?:了)?的(?:任务|那些|东西)?.{0,4}(?:在哪|去哪|哪里|怎么看|到哪)|(?:去哪|哪里|在哪|怎么).{0,8}(?:看|找).{0,6}(?:做完|完成|勾掉)"), null, "tasks", () => PromptLanguage.A(
            "在「任务」页最下面的「已完成」里，点开就能看到；点「标为未完成」就放回来。", "At the bottom of the Tasks page, under \"Completed\". \"Mark as not done\" there brings one back.", "Di bahagian bawah halaman Tugas, di bawah bahagian yang sudah siap; di situ anda boleh menandakannya belum siap semula.")),
        new("sent", R(@"\b(?:my|our)\s+(?:stuff|data|files?|info(?:rmation)?|notes|things|calendar|documents?|lectures?)\b.{0,24}\b(?:sent|uploaded|shared|leaked?|leave|go(?:es)?|server|cloud|online|private|safe)\b|\b(?:upload|send)s?\s+(?:my|our)\s+(?:stuff|data|files?|notes|things|documents?)\b.{0,20}\b(?:somewhere|anywhere|online|server|cloud|internet)\b|(?:我的)?(?:资料|数据|文件|日程|隐私|内容|东西).{0,8}(?:会不会|会|有没有|是不是)?.{0,4}(?:上传|发到网上|传到网上|发出去|泄露|传到(?:云|服务器)|发到(?:云|服务器))"), null, "privacy", Sent),
        new("sent", R(@"^\W*(?:(?:那|那么|包括|连|even|and|also|what\s+about|how\s+about)\s*)*(?:the\s+|my\s+)?(?:files?|pdfs?|notes|pictures?|photos?|documents?|slides|文件|图片|照片|资料|课件|笔记)(?:\s+(?:that\s+)?i\s+(?:add|import|upload|give|put)\w*(?:\s+in)?)?(?:\s+too|\s+as\s+well|呢|也是|也不会|也会|也)?(?:吗|么)?\W*$"),
            "privacy|cloud-accounts", "privacy", () => PromptLanguage.A("文件也一样。", "The same goes for your files. ", "Begitu juga dengan fail anda. ") + Sent()),
        new("handwriting", R(@"\bhand\s*-?\s*writ\w*\b|手写|手抄|字迹"), null, "ask-materials", () => PromptLanguage.A(
            "认字是给印刷的字做的，照片和扫描件都行。手写的字我们没有测过，读出来的要自己核对一遍。",
            "Reading text from pictures and scans is made for printed text. Handwriting was not tested, so check what comes out.",
            "Pembacaan teks daripada foto dan imbasan dibuat untuk teks bercetak. Tulisan tangan belum diuji, jadi semak hasilnya.")),
        new("ignored", R(@"\bignor\w*\b.{0,30}\b(?:mistake|accident\w*|back|undo|wrong|return)\b|\b(?:mistake|accident\w*|back|undo)\b.{0,24}\bignor\w*\b|(?:不小心|误|手滑|点错).{0,8}忽略|忽略.{0,10}(?:找回|恢复|回来|还在|撤销|后悔)"), null, "confirm", () => PromptLanguage.A(
            "在这里点了忽略以后，马上说「还是留着」，那张卡就放回来，还在等你确认。隔了一阵子就再说一遍那件事，我重新记一张。",
            "Right after a card is ignored here, say \"keep it\", and it waits again. Later on, tell me once more what it was, and I make a new card.",
            "Sebaik sahaja kad diabaikan di sini, katakan \"simpan\", dan kad itu menunggu semula. Selepas itu, beritahu saya sekali lagi dan saya buat kad baharu.")),
        new("train", R(@"\btrain(?:s|ed|ing)?\s+(?:\w+\s+){0,3}(?:on|with|using)\s+(?:my|our|what\s+i)\b|\b(?:my|our)\b.{0,30}\bto\s+train\b(?!\s+(?:station|to|from|at)\b)|(?:拿|用)我的.{0,10}训练"), null, "privacy", () => PromptLanguage.A(
            "不会。你的资料留在这台电脑上，不会拿去训练模型。自己接了云端模型的话，要看那家服务商的规定。", "No. Your data stays on this computer and is not used to train a model. If you add a cloud model yourself, look at the rules of its provider.", "Tidak. Data anda kekal pada komputer ini dan tidak digunakan untuk melatih model. Jika anda menambah model awan sendiri, lihat peraturan penyedianya.")),
        new("dark", R(@"(?:晚上|夜里|天黑|到点|自动).{0,6}(?:切换|变(?:深|暗|黑)|换成?(?:深|暗)|(?:深色|夜间))|(?:深色|夜间).{0,8}(?:自动|定时|晚上)|\b(?:dark|night)\s*(?:mode|theme)?\b.{0,24}\b(?:automatic(?:ally)?|by\s+itself|at\s+night|on\s+its\s+own|schedule)\b|\b(?:automatic(?:ally)?|by\s+itself)\b.{0,24}\bdark\b"), null, "appearance", Dark),
        new("dark", R(@"(?:晚上|夜里|自己|自动).{0,6}(?:切换|换|变)|\b(?:automatic(?:ally)?|by\s+itself|at\s+night|on\s+its\s+own)\b"), "appearance", "appearance", Dark),
        new("moves", R(@"提醒.{0,8}(?:跟着|一起|一块|也会|也能|还在|还有)|\breminders?\b.{0,30}\b(?:too|also|as\s+well|come|move|go\s+with|still)\b"), "move-computer", "move-computer", () => PromptLanguage.A(
            "会。提醒是程序按日历和任务出的，日历和任务搬过去了，新电脑上照样提醒。", "Yes. Reminders come from your calendar and your tasks, so once these are on the new computer, it reminds you there.", "Ya. Peringatan datang daripada kalendar dan tugas anda, jadi apabila kedua-duanya sudah ada pada komputer baharu, anda diperingatkan di sana.")),
        new("tongues", R(@"(?:支持|能(?:用|说|讲|看懂|听懂)|会(?:说|讲)?|可以(?:用|说|讲)?|有(?:没有)?)\s*(?:马来语|马来文|国语|英语|英文|中文|华语|华文|普通话)(?:版|界面)?(?:吗|么|不|嘛|没有?|？|\?|$)|\b(?:you|u|it|app|this|program|does|do|can)\b.{0,16}\b(?:support|speak|understand|come\s+in|available\s+in|have)\w*\s+(?:malay|bahasa(?:\s+melayu)?|english|chinese|mandarin)\b|\b(?:what|which|how\s+many)\s+languages?\b|(?:支持|有)(?:哪些|哪几种|几种|什么)语言"), null, "language-keys", () => PromptLanguage.A(
            "界面有中文、英文和马来文，点左下角的「中 / EN / BM」切换（马来文没有经过真人校对）。你用哪种语言问，我就用哪种语言答；语音输入也能选这三种。",
            "The interface comes in Chinese, English and Malay; switch with 中 / EN / BM at the bottom left (no person has proofread the Malay). I answer in the language you ask in, and voice input can be set to any of the three.",
            "Antara muka tersedia dalam bahasa Cina, Inggeris dan Melayu; tukar dengan 中 / EN / BM di bahagian bawah kiri (teks Melayu belum disemak oleh manusia). Saya menjawab dalam bahasa yang anda gunakan, dan input suara boleh ditetapkan kepada mana-mana daripada tiga bahasa itu.")),
        new("off", R(@"(?:关机|关掉?(?:了)?(?:电脑|程序|窗口|软件)|(?:电脑|程序|窗口|软件)(?:关|没开|关掉?)了?|没开(?:电脑|程序)|休眠|睡眠|合上|(?:把)?(?:你|它)(?:关掉?|退出)了?(?:以后|之后|后|的话)?|(?:关掉|关了|关闭|退出|不开)(?:你|它|软件|程序|窗口|电脑)?(?:以后|之后|后|的话)).{0,14}(?:提醒|响|弹出?来?|叫我|通知我)|关掉?(?:了)?窗口.{0,6}(?:响|弹)|(?:提醒|通知).{0,14}(?:关机|关了|关着|没开|休眠|合上)|\b(?:computer|laptop|pc|app|program|window|machine|screen|lid)\b.{0,24}\b(?:off|closed?|shut|asleep|minimi[sz]ed?|not\s+(?:open|running|on))\b.{0,60}\b(?:remind|notif)\w*|\b(?:remind|notif)\w*\b.{0,60}\b(?:computer|laptop|pc|app|program|window|machine|screen|lid)\b.{0,24}\b(?:off|closed?|shut|asleep|minimi[sz]ed?|not\s+(?:open|running|on))\b|\b(?:close|shut|turn\s+off|quit|exit|minimi[sz]e)\b.{0,14}\b(?:it|this|the\s+(?:app|program|window|laptop|computer|lid|pc)|my\s+(?:laptop|computer|pc))\b.{0,40}\b(?:remind|notif|beep|ring|alert|ping|pop)\w*|\b(?:remind|notif|beep|ring|alert|ping|pop)\w*\b.{0,40}\b(?:close|shut|turn\s+off|quit|exit|minimi[sz]e)\b.{0,14}\b(?:it|this|the\s+(?:app|program|window|laptop|computer|lid|pc)|my\s+(?:laptop|computer|pc))\b"),
            null, "reminder-settings", () => PromptLanguage.A(
            "不会。电脑开着、程序也开着，才有提醒，也不会推送到手机。想关掉窗口也收到提醒：在「设置」›「提醒设置」里勾上「关掉窗口后留在托盘，继续提醒」。",
            "No. It reminds you only while the computer is on and the program is running, and nothing is pushed to your phone. To keep the reminders after closing the window, turn on \"Keep running in the tray after the window is closed\" under Settings › Reminder settings.",
            "Tidak. Peringatan hanya muncul semasa komputer hidup dan program berjalan, dan tiada apa-apa dihantar ke telefon. Untuk terus menerima peringatan selepas tetingkap ditutup, hidupkan pilihan untuk kekal dalam dulang sistem pada tetapan peringatan.")),
        new("off", R(@"^\W*(?:那么?|如果|要是|假如|[，,\s])*(?:电脑|笔记本|程序|窗口|屏幕)(?:睡眠|休眠|睡着|关机|关掉?|合上|锁屏|熄屏)(?:了)?(?:呢|的话(?:呢)?|会怎么?样)\W*$|^\W*(?:(?:and|but|or|ok(?:ay)?|what)\W+)*(?:about\s+)?(?:if|when)\s+(?:the|my)\s+(?:laptop|computer|pc|screen|lid|app|window|program)(?:['’]?s|\s+is|\s+goes|\s+gets)?\s+(?:asleep|sleeping|off|closed|shut|locked|to\s+sleep|in\s+sleep\s+mode)\W*$"), "reminder-settings|reminders", "reminder-settings", OffTold),
        new("two", R(@"两台(?:电脑|笔记本).{0,8}(?:用|装|同时|一起)|\b(?:two|both|2|several)\s+(?:computers|laptops|pcs|machines)\b"), null, "move-computer", () => PromptLanguage.A(
            "两台电脑可以各用各的，中间不会同步。要把数据带过去，就用「搬到另一台电脑」复制一份；两台不要同时用同一个数据文件夹。",
            "Each computer can have its own copy, but they do not sync. To take your data along, make a copy with \"Move to another computer\"; two computers must not use the same data folder at the same time.",
            "Setiap komputer boleh mempunyai salinannya sendiri, tetapi kedua-duanya tidak disegerakkan. Untuk membawa data anda, buat salinan untuk komputer lain; dua komputer tidak boleh menggunakan folder data yang sama serentak.")),
        // "can i still keep both", behind the page that says what the orange mark is (12-28)
        new("both", R(@"\b(?:keep|have|leave|stay|put|add)\b.{0,20}\b(?:both|two|them)\b|\bboth\b.{0,20}\b(?:stay|ok(?:ay)?|fine|keep|allowed|there)\b|(?:能|可以|还能|还可以)?(?:两[件个条]|都).{0,4}(?:留|保留|放|在|要)(?:着|下)?(?:吗|么|不|吧)?\W*$"), "add-schedule", "add-schedule", () => PromptLanguage.A(
            "可以，两件都能留着。橙底加粗只是提醒同一时间还有别的安排，不拦你。", "Yes, both can stay. Bold on orange only tells you that something else is at the same time; nothing stops you.", "Ya, kedua-duanya boleh kekal. Tulisan tebal berlatar jingga hanya memberitahu ada perkara lain pada masa yang sama.")),
        // 「要我把密码告诉你吗」 (12-28)
        new("password", R(@"密码.{0,12}(?:告诉|发给|说给|输给|给)(?:你|助手)|(?:告诉|发给|给)(?:你|助手).{0,6}密码|\b(?:give|tell|send|type|share|write)\b.{0,16}\b(?:you|u)\b.{0,16}\bpasswords?\b|\bpasswords?\b.{0,30}\b(?:to\s+(?:you|u)|here|in\s+(?:the\s+|this\s+)?chat)\b|\b(?:you|u)\b.{0,12}\b(?:need|want)\b.{0,14}\bpassword"), null, "portal", () => PromptLanguage.A(
            "不用，也别把密码写在聊天里。门户由你自己在弹出的窗口里登录，程序不保存你的密码；直接连邮箱时，应用专用密码填在「设置」›「邮件读取」里。",
            "No, and please do not type a password into this chat. You sign in to the portal yourself in its own window, and the program does not keep your password; for a mailbox connected directly, the app password goes under Settings › \"Mail reading\".",
            "Tidak, dan jangan taip kata laluan dalam sembang ini. Anda log masuk ke portal sendiri dalam tetingkapnya, dan program tidak menyimpan kata laluan anda; untuk peti mel yang disambung terus, kata laluan aplikasi diisi dalam tetapan pembacaan mel.")),
        // 「聊天记录也一起过去吗」, behind the page on a new computer: the chats stand in the same data (DataMove.cs)
        new("chats", R(@"聊天|对话|记录|\bchats?\b|\bconversations?\b|\bhistory\b"), "move-computer", "move-computer", () => PromptLanguage.A(
            "会，聊天记录和日程、任务在同一份数据里，一起复制过去。到了新电脑要重新弄的是：登录门户、云端模型的密钥、邮箱的应用专用密码、选邮件文件夹、下载用过的模型。",
            "Yes. The chats are in the same data as your calendar and tasks, and are copied along. To do again on the new computer: sign in to the portal, the key of a cloud model, the app password of a mailbox, the mail folders, and the models you had downloaded.",
            "Ya. Sembang berada dalam data yang sama dengan kalendar dan tugas anda, dan disalin bersama. Yang perlu dibuat semula pada komputer baharu: log masuk ke portal, kunci model awan, kata laluan aplikasi peti mel, folder mel, dan model yang telah dimuat turun.")),
        // 「你能看到吗哈哈」, of the moon (12-28)
        new("sees", R(@"^\W*(?:那|所以|诶)?你(?:也|那边)?(?:能|可以)?看(?:得)?(?:到|见)(?:它|月亮|我|外面|了)?(?:吗|么|不|没)\W*(?:哈+|呢|呀|嘿+)*\W*$|^\W*(?:can|could)\s+(?:you|u)\s+(?:even\s+|actually\s+)?see\s+(?:it|that|this|me|outside)(?:\s+(?:too|as\s+well))?\W*(?:lol|haha\w*|lah)?\W*$"), null, "", () => PromptLanguage.A(
            "看不到。我只看得到你放进来的资料和图片、读到的邮件，还有你的日历和任务。", "No. I only see the materials and pictures you put in, the mail that was read, and your calendar and tasks.", "Tidak. Saya hanya nampak bahan dan gambar yang anda masukkan, mel yang dibaca, serta kalendar dan tugas anda.")),
        new("slow", R(@"^(?!.*(?:我(?!的|问|们问)[^，,。你它？?]{0,8}慢|\b(?:am\s+i|i(?:['’]?m|\s+am|\s+feel)|im|we(?:['’]?re|\s+are))\b)).*?(?:(?:怎么|为什么|为啥)?(?:这么|好|有点|太|变)慢(?!慢)|(?:快一点|快点|更快|加快)(?:回答|吗|么|的办法)|\b(?:why|so|really|too|very)\b.{0,20}\bslow\b|\bmake\s+(?:it|you|this)\s+(?:faster|quicker)\b|\bspeed\s+(?:it|this|you)\s+up\b|\b(?:laggy|lagging)\b|\btak(?:es?|ing)\s+(?:so|too)\s+long\s+to\s+(?:answer|reply|load|respond)\b)"), null, "models", () => PromptLanguage.A(
            "回答是这台电脑上的模型算的：没有独立显卡，或者同时开着别的大程序，就会慢；第一次提问还要先把模型读进来。想快一点，就关掉别的大程序，或者在「设置」›「模型配置」里换小一点的模型。",
            "Answers are worked out by a model on this computer: without a graphics card, or with other big programs open, that is slow, and before the first answer the model has to load. To make it faster, close other big programs or choose a smaller model under Settings › Model configuration.",
            "Jawapan dikira oleh model pada komputer ini: tanpa kad grafik, atau semasa program besar lain dibuka, ia perlahan, dan model perlu dimuatkan sebelum jawapan pertama. Untuk mempercepatnya, tutup program besar lain atau pilih model yang lebih kecil dalam tetapan model.")),
    ];

    private static string OffTold() => All.First(f => f.Id == "off").Says();

    private static string Dark() => PromptLanguage.A(
        "不会自己按钟点换。选「跟随 Windows」，Windows 换成深色时它就跟着换：在「设置」›「外观」的「颜色」里选。",
        "Not by the clock. Choose \"Same as Windows\" under Settings › Appearance › Colours, and it turns dark when Windows does.",
        "Bukan mengikut jam. Pilih supaya warnanya sama dengan Windows dalam tetapan paparan, dan ia menjadi gelap apabila Windows bertukar gelap.");

    /// <summary>The fact this question asks for; <paramref name="page"/> is the page that was told of just before.</summary>
    public static Fact? Of(string said, string? page)
    {
        var s = said.Trim();
        if (s.Length is < 3 or > 90 || s.Contains('\n')) return null;
        return All.FirstOrDefault(f => f.After is null && f.Asks.IsMatch(s)) ?? (page is { Length: > 0 } ? All.FirstOrDefault(f => f.After is { } after && after.Split('|').Contains(page) && f.Asks.IsMatch(s)) : null);
    }
}

public static partial class FrameMessages
{
    /// <summary>Where more stands on a fact about the program.</summary>
    public static string T454(string title) => PromptLanguage.A($"\n详细的见使用说明《{title}》。", $"\nMore on this: the guide topic \"{title}\".", $"\nMaklumat lanjut: topik panduan \"{title}\".");
}

public sealed partial class CogniCustosRuntime
{
    private AppFacts.Fact? AfOf(string message) =>
        CurrentFrame is { Waiting: not "none" } && !(AsksByForm(message) && message.Trim().Length > 5) || NamedCard(message) || SeesIt(message) ? null : AppFacts.Of(message, _guidePage is { } last && _turnNo - last.Turn <= 2 ? last.Id : null);

    /// <summary>The sentence speaks of something that waits, by its name: "does it send the photo to Mei" is not about the program.</summary>
    private bool NamedCard(string message) => Gate.Pending().Any(p => PlannerTools.SplitPlace(BareName(p.Title)).Title.Trim() is { Length: > 2 } name && message.Contains(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>"can you see it", right behind a picture or a file that was put in: that one is seen.</summary>
    private bool SeesIt(string message) => Regex.IsMatch(message, @"看(?:得)?(?:到|见)|\bsee\b", RegexOptions.IgnoreCase) && _talkSoFar.TakeLast(2).Any(t => Regex.IsMatch(t.Said + "\n" + t.Answer, @"图|照片|截图|文件|资料|链接|\b(?:pictures?|photos?|screenshots?|files?|pdfs?|links?|images?)\b", RegexOptions.IgnoreCase));

    /// <summary>The model that answers, as the window names it.</summary>
    private string ModelNow()
    {
        if (ModelRoles.Last?.FirstOrDefault(r => r.Role == ModelRole.Reasoning) is { AnsweringInstead: null } row)
            return row.Engine switch
            {
                ModelEngine.BuiltIn => PromptLanguage.A($"内置的 {row.Name}，在这台电脑上跑", $"{row.Name}, built in; it runs on this computer", $"{row.Name}, terbina dalam program; ia berjalan pada komputer ini"),
                ModelEngine.Ollama => PromptLanguage.A($"{row.Name}，通过 Ollama 在这台电脑上跑", $"{row.Name}, run by Ollama on this computer", $"{row.Name}, dijalankan oleh Ollama pada komputer ini"),
                ModelEngine.Cloud => PromptLanguage.A($"{row.Name}，是在线模型", $"{row.Name}, an online model", $"{row.Name}, model dalam talian"),
                _ => row.Name,
            };
        var id = Models.All.FirstOrDefault(p => p.Role == ModelRole.Reasoning && p is not ICloudModelProvider)?.Id ?? string.Empty;
        return id.Length == 0 ? PromptLanguage.A("还没有选", "not chosen yet", "belum dipilih") : id[(id.IndexOf(':') + 1)..];
    }

    private ChatReply AfReply(string message, AppFacts.Fact fact)
    {
        if (CurrentFrame is { } idle) idle.Idle++;   // a question that stands open stays
        var language = message.Any(SearchTerms.IsCjk) ? "zh" : "en";
        var topic = fact.Page.Length > 0 ? Manual.Topic(fact.Page, language) : null;
        if (topic is not null) _guidePage = (topic.Id, _turnNo);
        _dpAt = _turnNo;
        Log?.Invoke("about the program: " + fact.Id);
        return Program(message, FrameReply(fact.Says().Replace("{model}", ModelNow(), StringComparison.Ordinal) + (topic is null ? string.Empty : FrameMessages.T454(PromptLanguage.AnswerMalay && Manual.MalayPage(topic.Id) is { } own ? own.Title : topic.Title))), "app-fact");
    }
}
