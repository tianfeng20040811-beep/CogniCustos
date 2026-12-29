namespace CogniCustos.Core;

/// <summary>
/// Design 49, 5-2 R2: the Malay form of the program's sentences that have no value in them, by their English form. A sentence with a
/// value carries its Malay form where it is written (the third argument of <see cref="PromptLanguage.L"/> and <see cref="PromptLanguage.A"/>);
/// one that is in neither place is shown in English. No person has proofread it, as with Lang.ms.axaml.
/// </summary>
internal static class MalaySentences
{
    public static string? Of(string english) => Table.GetValueOrDefault(english);

    /// <summary>For the self-test, which looks for lines whose English is no longer in the program.</summary>
    internal static IReadOnlyDictionary<string, string> All => Table;

    private static readonly Dictionary<string, string> Table = new(StringComparer.Ordinal)
    {
        ["I can't say more about this point without repeating myself. Try a smaller question, such as why it is so, or open the source and read the original."] =
            "Saya tidak dapat menerangkan perkara ini dengan lebih lanjut tanpa mengulang jawapan tadi. Cuba soalan yang lebih kecil, misalnya mengapa jadi begitu, atau buka sumbernya dan baca teks asalnya.",
        ["I can't say more about this point without repeating myself. Try a smaller question, such as why it is so, or ask for an example."] =
            "Saya tidak dapat menerangkan perkara ini dengan lebih lanjut tanpa mengulang jawapan tadi. Cuba soalan yang lebih kecil, misalnya mengapa jadi begitu, atau minta satu contoh.",
        ["no deadline"] =
            "tiada tarikh akhir",
        ["Sources: "] =
            "Sumber: ",
        ["The last step's tool call was written wrongly, so that step was not run."] =
            "Penggunaan alat pada langkah terakhir ditulis dengan salah, jadi langkah itu tidak dijalankan.",
        ["I tried to use a tool but wrote it wrongly, so nothing was done. Ask again in other words."] =
            "Saya cuba menggunakan satu alat tetapi salah menulisnya, jadi tiada apa-apa dilakukan. Tanya sekali lagi dengan perkataan lain.",
        ["write its notes"] =
            "menulis notanya",
        ["send anything to the cloud model"] =
            "menghantar apa-apa ke model awan",
        ["read a web page"] =
            "membaca halaman web",
        ["What you named this time was not planned separately."] =
            "Apa yang anda sebut kali ini tidak dirancang secara berasingan.",
        ["The model on this computer answered this time: the material used came by mail and is kept for the models here."] =
            "Kali ini model dalam komputer ini yang menjawab: bahan yang digunakan datang melalui e-mel dan hanya boleh dibaca oleh model dalam komputer ini.",
        ["Some material came by mail and is kept for the models on this computer; none is available, so it was not used."] =
            "Sesetengah bahan datang melalui e-mel dan hanya boleh dibaca oleh model dalam komputer ini; tiada model tempatan tersedia, jadi bahan itu tidak digunakan.",
        ["The answer held tool commands that were not run; they were removed and nothing was written."] =
            "Jawapan ini mengandungi perintah alat yang tidak dijalankan; perintah itu dibuang dan tiada apa-apa ditulis.",
        ["This was taken as a question, so no proposal was made; to change something, ask for it, e.g. \"schedule …\"."] =
            "Ayat ini dianggap sebagai soalan, jadi tiada cadangan dibuat; untuk mengubah sesuatu, nyatakan terus, contohnya \"jadualkan …\".",
        ["No new proposal was made this time, so nothing was written (earlier ones are under To confirm)."] =
            "Tiada cadangan baharu dibuat kali ini, jadi tiada apa-apa ditulis (yang terdahulu ada di Pengesahan).",
        ["The model did not give an answer this time. Try asking in different words."] =
            "Model tidak memberikan jawapan kali ini. Cuba tanya dengan perkataan lain.",
        ["The text from the picture is shown above; the model gave no answer this time."] =
            "Teks daripada gambar ditunjukkan di atas; model tidak memberikan jawapan kali ini.",
        ["After several steps there is still no answer, and nothing was written. Ask again in other words."] =
            "Selepas beberapa langkah masih tiada jawapan, dan tiada apa-apa ditulis. Tanya sekali lagi dengan perkataan lain.",
        ["Add to my calendar"] =
            "Tambah ke kalendar saya",
        [" (past)"] =
            " (sudah lepas)",
        ["No dated items were found in these files. Nothing was put under To confirm."] =
            "Tiada item bertarikh ditemui dalam fail ini. Tiada apa-apa diletakkan di Pengesahan.",
        ["No text could be read from these files. Nothing was put under To confirm."] =
            "Tiada teks yang dapat dibaca daripada fail ini. Tiada apa-apa diletakkan di Pengesahan.",
        ["These files are no longer on this computer. Nothing was put under To confirm. You can get them from the mail again."] =
            "Semua fail ini sudah tiada dalam komputer ini. Tiada apa-apa diletakkan di Pengesahan. Anda boleh mengambilnya daripada e-mel semula.",
        ["This file is no longer on this computer. Nothing was put under To confirm. You can get it from the mail again."] =
            "Fail ini sudah tiada dalam komputer ini. Tiada apa-apa diletakkan di Pengesahan. Anda boleh mengambilnya daripada e-mel semula.",
        ["all day"] =
            "sepanjang hari",
        ["To drop them, use the buttons below."] =
            "Untuk membatalkannya, gunakan butang di bawah.",
        [" No date could be read; to add something, say the day, the time and what it is."] =
            " Tiada tarikh yang dapat dibaca; untuk menambah sesuatu, sebut hari, masa dan perkaranya.",
        [" To add or change something, say which item, the day and the time, or use the Calendar page."] =
            " Untuk menambah atau mengubah sesuatu, sebut item yang mana, hari dan masanya, atau gunakan halaman Kalendar.",
        ["Text read from the picture:\n"] =
            "Teks yang dibaca daripada gambar:\n",
        ["the entry was not found in the calendar afterwards"] =
            "selepas ditulis, entri itu tidak ditemui dalam kalendar",
        ["Used the text of the picture you sent before."] =
            "Teks daripada gambar yang anda hantar sebelum ini digunakan.",
        ["The item that has passed was not added."] =
            "Item yang sudah lepas tidak ditambah.",
        ["That question has expired and nothing was added. Send your message (with the picture or the text) again."] =
            "Soalan itu sudah tamat tempoh dan tiada apa-apa ditambah. Hantar mesej anda (bersama-sama gambar atau teks) sekali lagi.",
        [" The link was read from a picture. Check it before you open it."] =
            " Pautan ini dibaca daripada gambar. Semak sebelum anda membukanya.",
        [" The link is in the original notice. You can paste it under \"Edit\"."] =
            " Pautannya ada dalam notis asal. Anda boleh menampalkannya di \"Sunting\".",
        ["No email has been read yet. Turn on mail reading in Settings first."] =
            "Belum ada e-mel yang dibaca. Hidupkan pembacaan e-mel dalam Tetapan dahulu.",
        ["No email was read in the last 7 days. These are older:"] =
            "Tiada e-mel dibaca dalam 7 hari kebelakangan ini. Yang berikut lebih lama:",
        ["no mail source is set up"] =
            "tiada sumber e-mel disediakan",
        ["the mail folder was not found"] =
            "folder e-mel tidak ditemui",
        ["the mail folder has no mail"] =
            "folder e-mel tiada e-mel",
        ["no mailbox is chosen"] =
            "tiada peti mel dipilih",
        ["Thunderbird was not found"] =
            "Thunderbird tidak ditemui",
        ["the read before it had not finished"] =
            "bacaan sebelumnya belum selesai",
        ["the folder chosen is the program's own"] =
            "folder yang dipilih ialah folder program sendiri",
        ["signing in to the mailbox failed"] =
            "log masuk ke peti mel gagal",
        ["the mail server could not be reached"] =
            "pelayan e-mel tidak dapat dihubungi",
        ["the mail server's security certificate did not pass the check"] =
            "sijil keselamatan pelayan e-mel tidak lulus semakan",
        ["there is no app password this computer can use"] =
            "tiada kata laluan aplikasi yang boleh digunakan oleh komputer ini",
        ["something went wrong while reading"] =
            "berlaku masalah semasa membaca",
        ["no date"] =
            "tarikh tidak diketahui",
        ["taken"] =
            "sudah diambil",
        ["still in the mail"] =
            "masih dalam e-mel",
        ["not taken"] =
            "tidak diambil",
        ["only the name is left"] =
            "hanya nama fail yang tinggal",
        ["None of the emails read so far came with a file."] =
            "Tiada satu pun e-mel yang dibaca setakat ini mempunyai lampiran.",
        ["None of these files can go into the knowledge base. It takes PDF, Word, PowerPoint, txt and md files stored on this computer."] =
            "Tiada satu pun fail ini boleh dimasukkan ke dalam pangkalan pengetahuan. Pangkalan ini menerima fail PDF, Word, PowerPoint, txt dan md yang disimpan dalam komputer ini.",
        ["This copy of the program has no guide files, so I cannot answer this."] =
            "Salinan aplikasi ini tidak mempunyai fail panduan, jadi saya tidak dapat menjawab soalan ini.",
        ["From the app's own notes and code: "] =
            "Daripada nota dan kod aplikasi sendiri: ",
        ["the task was not found in your tasks afterwards"] =
            "selepas ditambah, tugas itu tidak ditemui dalam tugas anda",
        ["This came back as it was. Say more exactly what to change."] =
            "Teks ini tidak berubah daripada asalnya. Nyatakan dengan lebih tepat apa yang perlu diubah.",
        ["Part of this was not translated. Read it through before you use it."] =
            "Sebahagian daripada teks ini tidak diterjemahkan. Baca semuanya sebelum anda menggunakannya.",
        ["Not all of it was changed. Read it through before you use it."] =
            "Tidak semua bahagian diubah. Baca semuanya sebelum anda menggunakannya.",
        ["the built-in text reader"] =
            "pembaca teks terbina dalam",
        ["the vision model"] =
            "model penglihatan",
        ["Ollama is not running"] =
            "Ollama tidak berjalan",
        ["no vision model is installed"] =
            "tiada model penglihatan dipasang",
        ["the vision model is not on this computer"] =
            "model penglihatan bukan dalam komputer ini",
        ["this build has no vision model"] =
            "binaan ini tidak mempunyai model penglihatan",
        ["no text was read"] =
            "tiada teks yang dapat dibaca",
        ["assignments"] =
            "tugasan",
        ["exams"] =
            "peperiksaan",
        ["time changes"] =
            "perubahan masa",
        ["still under To confirm"] =
            "masih di Pengesahan",
        ["written to the calendar"] =
            "sudah ditulis ke dalam kalendar",
        ["ignored"] =
            "diabaikan",
        ["AI summary: "] =
            "Ringkasan AI: ",
        ["Opening: "] =
            "Permulaan: ",
        ["Links (host names only): "] =
            "Pautan (nama hos sahaja): ",
        ["Attachments: "] =
            "Lampiran: ",
        ["Opening text: "] =
            "Teks permulaan: ",
        ["you chose to have the local model answer this question (it had already been sent to the cloud)"] =
            "anda memilih supaya model tempatan menjawab soalan ini (soalan ini sudah dihantar ke awan)",
        ["Not sent"] =
            "Tidak dihantar",
        ["(untitled)"] =
            "(tanpa tajuk)",
        ["nothing needs planning now"] =
            "tiada apa-apa yang perlu dirancang sekarang",
        ["these already have enough study time"] =
            "yang ini sudah mempunyai masa belajar yang mencukupi",
        ["there is no free time"] =
            "tiada masa lapang",
        ["So nothing more was planned; add more in the calendar if you want it."] =
            "Jadi tiada lagi yang dirancang; tambah sendiri dalam kalendar jika anda mahu.",
        ["The study plan draft is still waiting under To confirm; nothing was changed. To drop it, use “Discard” on the plan page."] =
            "Draf pelan belajar masih menunggu di Pengesahan; tiada apa-apa diubah. Untuk membuangnya, gunakan \"Buang\" pada halaman pelan.",
        ["No study plan draft is waiting for you. Study blocks you confirmed are in the calendar, where you can view or delete them; to plan anew, use “Plan my study”."] =
            "Tiada draf pelan belajar yang menunggu anda. Blok belajar yang anda sahkan ada dalam kalendar; anda boleh melihat atau memadamnya di situ. Untuk membuat pelan baharu, gunakan \"Rancang masa belajar saya\".",
        ["Some guidance was not understood and was not followed; the plan page shows which."] =
            "Sesetengah panduan tidak difahami dan tidak diikuti; lihat panduan itu di halaman pelan.",
        ["Nothing is written yet: the plan waits under To confirm until you confirm it."] =
            "Belum ada apa-apa ditulis: pelan ini menunggu di Pengesahan sehingga anda mengesahkannya.",
        ["The built-in model file does not exist"] =
            "Fail model terbina dalam tidak wujud",
        ["The model file's folder path has non-English characters, which the built-in model cannot read, and no folder with a plain English path was found for a copy. Unzip the app into a folder whose path has only English letters (for example D:\\CogniCustos) and try again."] =
            "Laluan folder fail model mengandungi aksara bukan Inggeris, yang tidak dapat dibaca oleh model terbina dalam, dan tiada folder dengan laluan huruf Inggeris ditemui untuk menyimpan salinannya. Ekstrak aplikasi ini ke dalam folder yang laluannya hanya mengandungi huruf Inggeris (contohnya D:\\CogniCustos) dan cuba lagi.",
        ["The built-in model's native library could not be loaded; this computer may be missing the Microsoft Visual C++ runtime. The package carries those files (msvcp140.dll, vcruntime140.dll and others), so check nothing was left out when unzipping; or use Ollama or a cloud model instead."] =
            "Pustaka asli model terbina dalam tidak dapat dimuatkan; masa jalan Microsoft Visual C++ mungkin tiada dalam komputer ini. Pakej ini mengandungi fail itu (msvcp140.dll, vcruntime140.dll dan lain-lain), jadi pastikan tiada fail yang tertinggal semasa mengekstraknya; atau gunakan Ollama atau model awan.",
        ["The cloud reply has no choices[0].message.content"] =
            "Balasan awan tidak mengandungi choices[0].message.content",
        ["No speech recognition engine is installed (Windows speech recognition is not turned on)."] =
            "Tiada enjin pengecaman pertuturan yang dipasang (pengecaman pertuturan Windows belum dihidupkan).",
        ["No usable microphone or speech recognition engine: "] =
            "Tiada mikrofon atau enjin pengecaman pertuturan yang boleh digunakan: ",
        ["Stopped; nothing was heard."] =
            "Dihentikan; tiada apa-apa yang didengar.",
        ["Nothing was heard."] =
            "Tiada apa-apa yang didengar.",
        ["Speech recognition failed: "] =
            "Pengecaman pertuturan gagal: ",
        ["Windows has no speech recognition for this language."] =
            "Windows tidak mempunyai pengecaman pertuturan untuk bahasa ini.",
        ["Not a PNG picture with sides of 64 to 1024 pixels."] =
            "Bukan gambar PNG dengan sisi antara 64 dengan 1024 piksel.",
        ["Check failed: the SHA-256 does not match; deleted"] =
            "Semakan gagal: SHA-256 tidak sepadan; fail telah dipadam",
        ["size and checksum match"] =
            "saiz dan nilai semakan sepadan",
        ["the size matches; this file has no checksum to compare"] =
            "saiznya sepadan; fail ini tidak mempunyai nilai semakan untuk dibandingkan",
        ["Download cancelled; nothing was left behind"] =
            "Muat turun dibatalkan; tiada fail yang tertinggal",
        ["Mark as done"] =
            "Tandakan selesai",
        ["The saved API key cannot be opened on this computer, so the cloud model was not saved. Enter the key again."] =
            "Kunci API yang disimpan tidak dapat dibuka dalam komputer ini, jadi model awan tidak disimpan. Masukkan kunci itu semula.",
        ["The address changed: enter the API key again. The saved key only goes to the address it was saved for."] =
            "Alamat telah berubah: masukkan kunci API semula. Kunci yang disimpan hanya dihantar ke alamat asalnya.",
        ["Enter the model name."] =
            "Masukkan nama model.",
        ["Enter the URL (OpenAI format)."] =
            "Masukkan URL (format OpenAI).",
        ["The URL must be a full http(s) address."] =
            "URL mestilah alamat http(s) yang penuh.",
        ["The cloud is asked first; the local model when it cannot be reached"] =
            "Awan ditanya dahulu; model tempatan apabila awan tidak dapat dihubungi",
        ["The cloud is not asked; only the local model answers"] =
            "Awan tidak ditanya; hanya model tempatan yang menjawab",
        ["Cloud model removed"] =
            "Model awan dibuang",
        ["This computer cannot open this account's API key. Edit the account and enter the key again first."] =
            "Komputer ini tidak dapat membuka kunci API bagi akaun ini. Sunting akaun itu dan masukkan kuncinya semula dahulu.",
        ["Enter the API key."] =
            "Masukkan kunci API.",
        ["The account and its API key were removed"] =
            "Akaun itu dan kunci APInya telah dibuang",
        ["Not set up: the local model answers"] =
            "Belum disediakan: model tempatan yang menjawab",
        ["From the chat"] =
            "Daripada sembang",
        ["Add to calendar: "] =
            "Tambah ke kalendar: ",
        ["This study plan is no longer waiting."] =
            "Pelan belajar ini sudah tiada di Pengesahan.",
        ["That block is no longer in the draft."] =
            "Blok itu sudah tiada dalam draf.",
        ["That block is already over."] =
            "Blok itu sudah lepas.",
        ["Cannot confirm yet: no block is chosen."] =
            "Belum dapat disahkan: tiada blok dipilih.",
        ["Cannot confirm yet: a block overlaps the calendar."] =
            "Belum dapat disahkan: satu blok bertindih dengan kalendar.",
        ["Confirm and add it"] =
            "Sahkan dan tambah",
        ["Ignore this one"] =
            "Abaikan yang ini",
        ["Confirm and write it"] =
            "Sahkan dan tulis",
        ["Ignore all"] =
            "Abaikan semua",
        ["From a picture"] =
            "Daripada gambar",
        ["From pasted text"] =
            "Daripada teks yang ditampal",
        ["There is no such course."] =
            "Tiada kursus sedemikian.",
        ["Give a folder."] =
            "Isi satu folder.",
        ["This is not a usable folder path."] =
            "Ini bukan laluan folder yang boleh digunakan.",
        ["This is a file, not a folder. Drop a folder here, or choose one."] =
            "Ini fail, bukan folder. Seret satu folder ke sini, atau pilih folder.",
        ["There is no settings file."] =
            "Tiada fail tetapan.",
        ["The new data folder cannot be inside the current one; nothing was copied."] =
            "Folder data baharu tidak boleh berada di dalam folder sekarang; tiada apa-apa disalin.",
        ["That folder is not empty, so nothing was copied. Choose an empty folder."] =
            "Folder itu tidak kosong, jadi tiada apa-apa disalin. Pilih folder kosong.",
        ["Cancelled. Nothing was copied and the data folder is unchanged."] =
            "Dibatalkan. Tiada apa-apa disalin dan folder data tidak berubah.",
        ["Too little text is boxed (under 40 characters) for a mind map. Box more and try again."] =
            "Teks dalam kotak terlalu sedikit (kurang daripada 40 aksara) untuk dijadikan peta minda. Besarkan kotak dan cuba lagi.",
        ["Too little text is boxed. Box the whole question and try again."] =
            "Teks dalam kotak terlalu sedikit. Masukkan seluruh soalan ke dalam kotak dan cuba lagi.",
        ["No reasoning model is available. "] =
            "Tiada model penaakulan yang tersedia. ",
        ["This quick action has no instruction."] =
            "Tindakan pantas ini tidak mempunyai arahan.",
        ["The model failed this time: "] =
            "Model gagal kali ini: ",
        ["(This file has no readable text layer; it may be all images.)"] =
            "(Fail ini tidak mempunyai lapisan teks yang boleh dibaca; mungkin semuanya gambar.)",
        ["(and nothing in the region could be read as text.)"] =
            "(dan tiada apa-apa dalam kawasan itu yang dapat dibaca sebagai teks.)",
        ["This file came by mail and is kept for the models on this computer; none is available here."] =
            "Fail ini datang melalui e-mel dan hanya boleh dibaca oleh model dalam komputer ini; tiada model tempatan yang tersedia sekarang.",
        ["No model is available."] =
            "Tiada model yang tersedia.",
        ["The download site cannot be reached; check the network"] =
            "Laman muat turun tidak dapat dihubungi; semak rangkaian",
        ["No answer for too long"] =
            "Tiada jawapan selepas menunggu terlalu lama",
        ["Not enough disk space"] =
            "Ruang cakera tidak mencukupi",
        ["The data folder cannot be written"] =
            "Folder data tidak boleh ditulis",
        ["The downloaded file is damaged and was deleted; try again"] =
            "Fail yang dimuat turun rosak dan telah dipadam; cuba lagi",
        ["The download did not finish"] =
            "Muat turun tidak berjaya",
        ["Enter the email address."] =
            "Masukkan alamat e-mel.",
        ["Enter the IMAP server."] =
            "Masukkan pelayan IMAP.",
        ["The port must be in the range 1-65535."] =
            "Port mesti dalam julat 1-65535.",
        ["Enter the app password (not the sign-in password)."] =
            "Masukkan kata laluan aplikasi (bukan kata laluan log masuk).",
        ["The file that keeps app passwords is in use by another program, so this password was not saved and is used only until the app closes; add the account again later to save it."] =
            "Fail yang menyimpan kata laluan aplikasi sedang digunakan oleh program lain, jadi kata laluan ini tidak disimpan dan hanya digunakan sehingga aplikasi ditutup; tambah akaun itu sekali lagi nanti untuk menyimpannya.",
        ["The old file that kept app passwords could not be read; a copy of it was kept in the same folder. This password is saved; enter the passwords of the other accounts again."] =
            "Fail lama yang menyimpan kata laluan aplikasi tidak dapat dibaca; salinannya disimpan dalam folder yang sama. Kata laluan ini telah disimpan; masukkan semula kata laluan bagi akaun yang lain.",
        ["The file that keeps app passwords cannot be read and could not be moved aside, so this password was not saved and is used only until the app closes."] =
            "Fail yang menyimpan kata laluan aplikasi tidak dapat dibaca dan tidak dapat dialihkan, jadi kata laluan ini tidak disimpan dan hanya digunakan sehingga aplikasi ditutup.",
        ["This version cannot store the app password encrypted; the one you entered is used only until the app closes."] =
            "Versi ini tidak dapat menyimpan kata laluan aplikasi secara tersulit; kata laluan yang anda masukkan hanya digunakan sehingga aplikasi ditutup.",
        ["Thunderbird's profile folder was not found"] =
            "Folder profil Thunderbird tidak ditemui",
        ["The accounts in Thunderbird are all here already"] =
            "Semua akaun dalam Thunderbird sudah ada di sini",
        ["No mail account found in Thunderbird"] =
            "Tiada akaun e-mel ditemui dalam Thunderbird",
        ["Item from the text"] =
            "Item daripada teks",
        ["Item from a picture"] =
            "Item daripada gambar",
        ["Exam"] =
            "Peperiksaan",
        ["Admin"] =
            "Pentadbiran",
        ["Event"] =
            "Acara",
        ["Assignment"] =
            "Tugasan",
        ["Notice"] =
            "Notis",
        ["No sources to read from"] =
            "Tiada sumber untuk dibaca",
        ["Important notice"] =
            "Notis penting",
        ["Important sender"] =
            "Pengirim penting",
        ["Important mail"] =
            "E-mel penting",
        ["Enter an address that starts with http(s)."] =
            "Masukkan alamat yang bermula dengan http atau https.",
        ["This address is already in the list"] =
            "Alamat ini sudah ada dalam senarai",
        ["Enter the domain to allow."] =
            "Masukkan domain yang hendak dibenarkan.",
        ["This built-in model is not on this computer."] =
            "Model terbina dalam ini tiada dalam komputer ini.",
        ["This name cannot be used as a local model."] =
            "Nama ini tidak boleh digunakan sebagai model tempatan.",
        ["On (Vulkan)"] =
            "Hidup (Vulkan)",
        ["Off (CPU)"] =
            "Mati (CPU)",
        ["Enter the model name as it is in Ollama (for example qwen2.5:7b)."] =
            "Masukkan nama model seperti dalam Ollama (contohnya qwen2.5:7b).",
        ["The built-in model is not installed; download it in Settings first, or keep using Ollama."] =
            "Model terbina dalam belum dipasang; muat turun model itu dalam Tetapan dahulu, atau terus gunakan Ollama.",
        ["Switched back to the built-in model"] =
            "Sudah bertukar semula kepada model terbina dalam",
        ["There is no built-in model to delete"] =
            "Tiada model terbina dalam yang boleh dipadam",
        ["; the copy that ships beside the program was not deleted and still works"] =
            "; salinan yang disertakan bersama-sama program tidak dipadam dan masih boleh digunakan",
        ["Built-in model not installed"] =
            "Model terbina dalam belum dipasang",
        ["No local model installed"] =
            "Tiada model tempatan dipasang",
        ["Calendar invitation"] =
            "Jemputan kalendar",
        ["This vision model is hosted in the cloud; pictures are only read on this computer, so it was not chosen."] =
            "Model penglihatan ini berada di awan; gambar hanya dibaca dalam komputer ini, jadi model ini tidak dipilih.",
        ["This cannot be chosen now."] =
            "Ini tidak dapat dipilih sekarang.",
        ["No cloud model is set up."] =
            "Tiada model awan disediakan.",
        ["Install it first, then test."] =
            "Pasang dahulu, kemudian uji.",
        ["the answer was empty"] =
            "jawapannya kosong",
        ["Pictures are only read on this computer, and the Ollama address in Settings is another machine."] =
            "Gambar hanya dibaca dalam komputer ini, tetapi alamat Ollama dalam Tetapan merujuk kepada komputer lain.",
        ["This row cannot be tested now."] =
            "Baris ini tidak dapat diuji sekarang.",
        ["Another model is being downloaded."] =
            "Model lain sedang dimuat turun.",
        ["The download was cancelled."] =
            "Muat turun dibatalkan.",
        ["This cannot be installed in this version."] =
            "Ini tidak dapat dipasang dalam versi ini.",
        ["Nothing can answer right now. Open Settings › Model configuration to see each role's state and what to do next."] =
            "Tiada model yang dapat menjawab sekarang. Buka Tetapan › Konfigurasi model untuk melihat status setiap peranan dan langkah seterusnya.",
        ["\nWhat works without a model:\n\n"] =
            "\nApa yang boleh dilakukan tanpa model:\n\n",
        ["Check failed: the download's SHA-256 does not match; deleted"] =
            "Semakan gagal: SHA-256 fail yang dimuat turun tidak sepadan; fail telah dipadam",
        ["Check failed: the model files are not in the download; deleted"] =
            "Semakan gagal: fail model tiada dalam muat turun; muat turun telah dipadam",
        ["Check failed: a model file's size or SHA-256 does not match; deleted"] =
            "Semakan gagal: saiz atau SHA-256 satu fail model tidak sepadan; fail telah dipadam",
        ["The cloud model failed this time: "] =
            "Model awan gagal kali ini: ",
        ["a password, passphrase or code"] =
            "kata laluan, frasa laluan atau kod pengesahan",
        ["an ID or student number"] =
            "nombor kad pengenalan atau nombor matrik",
        ["a phone number, email or home address"] =
            "nombor telefon, e-mel atau alamat rumah",
        ["a bank card or account number"] =
            "nombor kad atau akaun bank",
        ["health information"] =
            "maklumat kesihatan",
        ["other personal information"] =
            "maklumat peribadi yang lain",
        ["it timed out"] =
            "tamat masa",
        ["no local model could be used"] =
            "tiada model tempatan yang boleh digunakan",
        ["the text is long and only its start was checked"] =
            "teks ini panjang dan hanya bahagian awalnya disemak",
        ["the model gave no verdict"] =
            "model tidak memberikan keputusan",
        ["Not sent: you chose not to send it when asked before sending."] =
            "Tidak dihantar: anda memilih untuk tidak menghantarnya apabila ditanya sebelum penghantaran.",
        ["Not sent: you cancelled it when asked before sending."] =
            "Tidak dihantar: anda membatalkannya apabila ditanya sebelum penghantaran.",
        ["This text holds sensitive information and is not sent to the cloud for embedding."] =
            "Teks ini mengandungi maklumat sensitif dan tidak dihantar ke awan untuk pembenaman.",
        ["Long-term"] =
            "Jangka panjang",
        ["Mid-term"] =
            "Jangka sederhana",
        ["Short-term"] =
            "Jangka pendek",
        ["  Calendar: empty"] =
            " Kalendar: kosong",
        ["  Deadline that day: "] =
            " Tarikh akhir hari itu: ",
        ["(nothing planned this week)"] =
            "(tiada apa-apa yang dirancang minggu ini)",
        ["Will not go from https to unencrypted http; stopped reading."] =
            "Tidak akan beralih daripada https ke http yang tidak disulitkan; bacaan dihentikan.",
        ["Redirected to an address that cannot be read."] =
            "Dialihkan ke alamat yang tidak dapat dibaca.",
        ["Reading failed: "] =
            "Bacaan gagal: ",
        ["Not an http(s) address."] =
            "Bukan alamat http(s).",
        ["The session expired: the portal redirected to a sign-in page, and the session was not sent there."] =
            "Sesi telah tamat tempoh: portal mengalihkan permintaan ke halaman log masuk, dan sesi itu tidak dihantar ke sana.",
        ["It was there last time; neither the month calendar nor the course page lists it now. Confirming archives it (nothing is deleted)."] =
            "Item ini ada pada bacaan yang lepas; kini item ini tiada dalam kalendar bulanan atau pada halaman kursus. Jika disahkan, item ini diarkibkan (tiada apa-apa dipadam).",
        ["The portal moved this deadline. Confirming changes the same task and its all-day entry."] =
            "Portal telah mengubah tarikh akhir ini. Jika disahkan, tugas yang sama dan entri sepanjang harinya akan diubah.",
        ["A task of yours has this name with another date than the portal's."] =
            "Satu tugas anda mempunyai nama yang sama, tetapi tarikhnya berbeza daripada tarikh di portal.",
        ["Confirming adds it to your tasks, with an all-day entry on that day."] =
            "Jika disahkan, item ini ditambah ke tugas anda, bersama-sama entri sepanjang hari pada hari tersebut.",
        ["The school portal has not been read on this computer yet (sign in and read it in Settings › School portal first)."] =
            "Portal universiti belum dibaca dalam komputer ini (log masuk dan baca portal di Tetapan › Portal universiti dahulu).",
        ["Nothing to hand in and no test from today on in what was read."] =
            "Tiada apa-apa yang perlu dihantar dan tiada ujian mulai hari ini dalam kandungan yang dibaca.",
        ["A built-in action cannot be deleted."] =
            "Tindakan terbina dalam tidak boleh dipadam.",
        ["The name cannot be empty."] =
            "Nama tidak boleh kosong.",
        ["The name cannot have a line break."] =
            "Nama tidak boleh mengandungi baris baharu.",
        ["The name is too long: at most 16 letters (a Chinese character counts as two)."] =
            "Nama terlalu panjang: paling banyak 16 huruf (satu aksara Cina dikira dua).",
        ["Another action already has this name."] =
            "Tindakan lain sudah menggunakan nama ini.",
        ["The instruction cannot be empty."] =
            "Arahan tidak boleh kosong.",
        ["The instruction is too long: at most 400 characters."] =
            "Arahan terlalu panjang: paling banyak 400 aksara.",
        ["The result is either text or a mind map."] =
            "Hasilnya sama ada teks atau peta minda.",
        ["This build has no speech recognition model attached."] =
            "Binaan ini tidak mempunyai model pengecaman pertuturan.",
        ["This page has no readable text (it may be drawn entirely by scripts, or be empty)."] =
            "Halaman ini tidak mempunyai teks yang boleh dibaca (mungkin dilukis sepenuhnya oleh skrip, atau kosong).",
        ["Name the domain first."] =
            "Nyatakan domain dahulu.",
        ["The cookie is empty."] =
            "Kuki kosong.",
        ["A cookie cannot contain line breaks."] =
            "Kuki tidak boleh mengandungi baris baharu.",
        ["A cookie looks like name=value; name2=value2."] =
            "Kuki berbentuk nama=nilai; nama2=nilai2.",
        ["Set (for this run only)"] =
            "Ditetapkan (untuk sesi ini sahaja)",
        ["Set (this run only)"] =
            "Ditetapkan (sesi ini sahaja)",
        ["Not set"] =
            "Belum ditetapkan",
        ["Sign in to the school portal"] =
            "Log masuk ke portal universiti",
        ["Sign in below. The app cannot see the password you type. When you have signed in, click 'Done signing in' at the top right."] =
            "Log masuk di bawah. Aplikasi tidak dapat melihat kata laluan yang anda taip. Selepas log masuk, klik 'Selesai log masuk' di kanan atas.",
        ["Opening the sign-in page…"] =
            "Sedang membuka halaman log masuk…",
        ["Done signing in"] =
            "Selesai log masuk",
        ["Cancel"] =
            "Batal",
        ["The saved cloud model key cannot be read on this computer. Enter it again in Settings."] =
            "Kunci model awan yang disimpan tidak dapat dibaca dalam komputer ini. Masukkan kunci itu semula dalam Tetapan.",
        ["A saved mail app password cannot be read on this computer. Enter it again in Settings, under Mail reading."] =
            "Kata laluan aplikasi e-mel yang disimpan tidak dapat dibaca dalam komputer ini. Masukkan kata laluan itu semula dalam Tetapan, di bawah Pembacaan e-mel.",
        ["That question has expired, and your calendar is as it was. Say again what to change."] =
            "Soalan itu sudah tamat tempoh, dan kalendar anda tidak berubah. Nyatakan sekali lagi apa yang hendak diubah.",
        ["Don't change"] =
            "Jangan ubah",
        ["Open Settings"] =
            "Buka Tetapan",
        ["The closest files in the app's source:"] =
            "Fail yang paling hampir dalam kod sumber aplikasi:",
        ["No file in the app's source matches that. Ask in other words, or name the feature as the screen does."] =
            "Tiada fail dalam kod sumber aplikasi yang sepadan. Tanya dengan perkataan lain, atau sebut nama ciri itu seperti yang tertulis pada skrin.",
        ["This copy of the app carries no source files, so I cannot say which file it is."] =
            "Salinan aplikasi ini tidak mengandungi fail kod sumber, jadi saya tidak dapat menyatakan failnya.",
        ["large-v3-turbo is downloaded and will be used after you restart the program; small is used for now."] =
            "large-v3-turbo sudah dimuat turun dan akan digunakan selepas anda memulakan semula program; buat masa ini small digunakan.",
        ["That sentence could not be recognised. Say it again."] =
            "Ayat itu tidak dapat dikenal pasti. Sebut sekali lagi.",
        ["No file is open."] =
            "Tiada fail dibuka.",
        ["The model did not write in the chosen language."] =
            "Model tidak menulis dalam bahasa yang dipilih.",
        ["Nothing planned in the next two weeks."] =
            "Tiada apa-apa yang dirancang dalam dua minggu akan datang.",
        ["✓ ready to confirm"] =
            "✓ sedia untuk disahkan",
        ["Mail attachment"] =
            "Lampiran e-mel",
        ["Pasted text"] =
            "Teks yang ditampal",
        ["Chat"] =
            "Sembang",
        ["Picture"] =
            "Gambar",
        ["To confirm"] =
            "Untuk disahkan",
        ["Nothing waiting for a decision."] =
            "Tiada apa-apa yang menunggu keputusan anda.",
        ["Notes"] =
            "Nota",
        ["No notes yet. Type below to talk to the assistant."] =
            "Belum ada nota. Taip di bawah untuk berbual dengan pembantu.",
        ["This item has already been decided."] =
            "Item ini sudah diputuskan.",
        ["There is nothing to edit in this item."] =
            "Tiada apa-apa yang boleh disunting dalam item ini.",
        ["Write a title."] =
            "Tulis tajuk.",
        ["Fill in both times, or leave both empty."] =
            "Isi kedua-dua masa, atau kosongkan kedua-duanya.",
        ["Pick a date."] =
            "Pilih tarikh.",
        ["The end must be later than the start."] =
            "Masa tamat mestilah lebih lewat daripada masa mula.",
        ["Not saved: "] =
            "Tidak dapat disimpan: ",
        ["Built-in · "] =
            "Terbina dalam · ",
        ["Enter a folder."] =
            "Masukkan folder.",
        ["Enter a full path (for example D:\\CogniCustos-data)."] =
            "Masukkan laluan penuh (contohnya D:\\CogniCustos-data).",
        ["That folder cannot be created; try another place."] =
            "Folder itu tidak dapat dicipta; cuba tempat lain.",
        ["Write what the task is."] =
            "Tulis kandungan tugas.",
        ["This task no longer exists."] =
            "Tugas ini sudah tiada.",
        ["No Thunderbird mail found"] =
            "Tiada e-mel Thunderbird ditemui",
        ["No page to read: add an address in Settings and allow its domain first."] =
            "Tiada halaman untuk dibaca: tambah alamat dalam Tetapan dan benarkan domainnya dahulu.",
        ["not set up"] =
            "belum disediakan",
        ["Allow this domain first, then set its cookie."] =
            "Benarkan domain ini dahulu, kemudian tetapkan kukinya.",
        ["Needs a login: "] =
            "Perlu log masuk: ",
        ["Fill in the model name first."] =
            "Isi nama model dahulu.",
        ["Fill in the endpoint address first."] =
            "Isi alamat titik akhir dahulu.",
        ["The endpoint address must be an absolute http(s) address."] =
            "Alamat titik akhir mestilah alamat http(s) yang penuh.",
        ["No reasoning model is available; set one up in Settings, then try again."] =
            "Tiada model penaakulan yang tersedia; sediakan satu dalam Tetapan, kemudian cuba lagi.",
        ["Cloud · "] =
            "Awan · ",
        ["No way to show this kind of change"] =
            "Perubahan jenis ini tidak dapat ditunjukkan",
        ["Task"] =
            "Tugas",
        ["Plan"] =
            "Pelan",
        ["(left out, not written) "] =
            "(tidak dimasukkan, tidak ditulis) ",
        ["Calendar entry"] =
            "Entri kalendar",
        ["Done"] =
            "Selesai",
        ["Knowledge base"] =
            "Pangkalan pengetahuan",
        ["Update task"] =
            "Kemas kini tugas",
        ["Update calendar entry"] =
            "Kemas kini entri kalendar",
        ["Download course file"] =
            "Muat turun fail kursus",
        ["Gone from the portal"] =
            "Tiada lagi di portal",
        ["Task and calendar"] =
            "Tugas dan kalendar",
        ["New time"] =
            "Masa baharu",
        ["long-term"] =
            "jangka panjang",
        ["medium-term"] =
            "jangka sederhana",
        ["short-term"] =
            "jangka pendek",
        ["There is no such account."] =
            "Tiada akaun sedemikian.",
        ["This is the model's translation; it may differ from the original."] =
            "Ini terjemahan oleh model; terjemahan ini mungkin berbeza daripada teks asal.",
        ["Nothing about this was found in your materials. What follows is the model's own answer; it has no source and may be wrong:"] =
            "Tiada apa-apa tentang hal ini ditemui dalam bahan anda. Yang berikut ialah jawapan model sendiri; jawapan ini tidak mempunyai sumber dan mungkin salah:",
        ["The buttons show the first 5 only. To add another, say its date or name."] =
            "Butang hanya menunjukkan 5 item yang pertama. Untuk menambah yang lain, sebut tarikh atau namanya.",
        ["The invitation's time zone is not known on this computer, so the times are as written."] =
            "Zon waktu jemputan ini tidak dikenali oleh komputer ini, jadi masanya ditunjukkan seperti yang tertulis.",
        ["What should I call it?"] =
            "Apakah nama perkara ini?",
        ["Put under To confirm. Click Confirm below to write it."] =
            "Sudah diletakkan di Pengesahan. Klik Sahkan di bawah untuk menulisnya ke dalam kalendar.",
        ["That is a lot at once. Give one to three items at a time. Nothing was added."] =
            "Terlalu banyak perkara sekali gus. Berikan satu hingga tiga perkara setiap kali. Tiada apa-apa ditambah.",
        ["An all-day entry has no timed reminder. Tell me a time if you want one."] =
            "Entri sepanjang hari tidak mempunyai peringatan pada waktu tertentu. Beritahu saya masanya jika anda mahukan peringatan.",
        ["I could not follow that; nothing was written. To add something, say the day, the time and what it is."] =
            "Saya tidak faham ayat itu; tiada apa-apa ditulis. Untuk menambah sesuatu, sebut hari, masa dan perkaranya.",
        ["This is already in your calendar. Change it on the Calendar page."] =
            "Entri ini sudah ada dalam kalendar anda. Ubah entri ini di halaman Kalendar.",
        ["OK, nothing was added."] =
            "Baik, tiada apa-apa ditambah.",
        ["I can't change that for you, and nothing was changed. What can be changed is under Settings; anything not there can't be changed yet."] =
            "Saya tidak dapat mengubahnya bagi pihak anda, dan tiada apa-apa diubah. Yang boleh diubah ada dalam Tetapan; yang tiada di situ belum boleh diubah.",
        ["The computer was too slow to read that sentence this time, so nothing was written. Sending it again should work."] =
            "Komputer terlalu perlahan untuk membaca ayat itu kali ini, jadi tiada apa-apa ditulis. Hantar sekali lagi; biasanya akan berjaya.",
        ["I did not find that in the text. Have another look at it, or ask in other words."] =
            "Saya tidak menemui jawapannya dalam teks itu. Lihat teks itu sekali lagi, atau tanya dengan perkataan lain.",
        ["That could not be changed; the waiting item is as it was."] =
            "Tidak dapat diubah; item yang menunggu masih seperti sebelum ini.",
        ["That question has expired. Say again what to add."] =
            "Soalan itu sudah tamat tempoh. Nyatakan sekali lagi apa yang hendak ditambah.",
        ["Yes"] =
            "Ya",
        ["Only the start"] =
            "Masa mula sahaja",
        ["No end time was given, so it is one hour for now."] =
            "Masa tamat tidak dinyatakan, jadi buat masa ini ditetapkan selama satu jam.",
        ["Nothing in your calendar or To confirm changed this time."] =
            "Tiada apa-apa yang berubah dalam kalendar anda atau di Pengesahan kali ini.",
        ["Deleting is done on the Calendar page. I have not deleted anything."] =
            "Pemadaman dilakukan di halaman Kalendar. Saya tidak memadam apa-apa.",
        ["OK. Nothing was changed."] =
            "Baik. Tiada apa-apa diubah.",
        ["Open this day in the calendar"] =
            "Buka hari tersebut dalam kalendar",
        ["Add as new"] =
            "Tambah sebagai baharu",
        ["No need"] =
            "Tidak perlu",
        ["That one is already under To confirm."] =
            "Item itu sudah ada di Pengesahan.",
        ["Yes, add this one"] =
            "Ya, tambah yang ini",
        ["These were already handled; nothing is waiting."] =
            "Semua ini sudah diuruskan; tiada apa-apa yang menunggu.",
        ["When is it due?"] =
            "Bilakah tarikh akhirnya?",
        ["No deadline"] =
            "Tiada tarikh akhir",
        ["All day"] =
            "Sepanjang hari",
        ["Morning"] =
            "Pagi",
        ["Afternoon"] =
            "Petang",
        ["Evening"] =
            "Malam",
        ["Text: "] =
            "Teks asal: ",
        ["Nothing is ticked."] =
            "Tiada apa-apa yang ditandakan.",
        ["picture"] =
            "gambar",
        ["Per day: "] =
            "Setiap hari: ",
        ["Only the later ones"] =
            "Hanya yang seterusnya",
        ["Don't add"] =
            "Jangan tambah",
        ["This one is already under To confirm."] =
            "Item ini sudah ada di Pengesahan.",
        ["No time that can go straight into the calendar was read in this email. Tell me the day, the time and what it is."] =
            "Tiada masa yang boleh terus dimasukkan ke dalam kalendar ditemui dalam e-mel ini. Beritahu saya hari, masa dan perkaranya.",
        ["Recent emails with files:"] =
            "E-mel terkini yang mempunyai fail:",
        ["This data folder was open on another computer within the last 10 minutes. If both use it at once, one can overwrite what the other wrote. Close the program there before you go on here."] =
            "Folder data ini dibuka di komputer lain dalam 10 minit yang lalu. Jika kedua-duanya digunakan serentak, data yang ditulis oleh satu komputer boleh menggantikan data daripada komputer yang lain. Tutup program di komputer itu dahulu sebelum anda meneruskan di sini.",
        ["Download failed: "] =
            "Muat turun gagal: ",
        ["Microsoft mailboxes no longer accept app passwords. Sign in with Thunderbird instead; the app reads it from there."] =
            "Peti mel Microsoft tidak lagi menerima kata laluan aplikasi. Sebaliknya, log masuk dengan Thunderbird; aplikasi akan membaca e-mel dari situ.",
        ["Stopped; the picture was not read."] =
            "Dihentikan; gambar tidak dibaca.",
        ["No text could be read from this picture."] =
            "Tiada teks yang dapat dibaca daripada gambar ini.",
        ["What does this picture say? Does it mention a date, a time or something to do?"] =
            "Apakah yang tertulis dalam gambar ini? Adakah gambar ini menyebut tarikh, masa atau perkara yang perlu dilakukan?",
        ["The text is long; only the first 1500 characters were given to the model."] =
            "Teks ini panjang; hanya 1500 aksara pertama diberikan kepada model.",
        ["Text was read, but no dated item was found, so nothing was put under To confirm. The text is attached; you can tell me the time directly."] =
            "Teks telah dibaca, tetapi tiada item bertarikh ditemui, jadi tiada apa-apa diletakkan di Pengesahan. Teks itu disertakan; anda boleh memberitahu saya masanya secara terus.",
        ["I could not tell which one."] =
            "Saya tidak dapat menentukan yang mana satu.",
        ["Read it another way"] =
            "Baca dengan cara lain",
        ["Paste the picture's text"] =
            "Tampalkan teks daripada gambar",
        ["Add it on the Calendar page"] =
            "Tambah di halaman Kalendar",
        ["Paste the picture's text here and send it; I will look for the items in it."] =
            "Tampalkan teks daripada gambar di sini dan hantarkan; saya akan mencari item di dalamnya.",
        ["This item is already waiting under To confirm."] =
            "Item ini sudah menunggu di Pengesahan.",
        ["This item is already in your calendar."] =
            "Item ini sudah ada dalam kalendar anda.",
        ["No reasoning model is available, so the picture was only read into text (shown above)."] =
            "Tiada model penaakulan yang tersedia, jadi gambar hanya ditukar menjadi teks (ditunjukkan di atas).",
        ["Nothing was put under To confirm or into the calendar this time."] =
            "Tiada apa-apa diletakkan di Pengesahan atau ditulis ke dalam kalendar kali ini.",
        ["(picture only)"] =
            "(gambar sahaja)",
        [" (has link)"] =
            " (ada pautan)",
        ["No microphone was found."] =
            "Tiada mikrofon ditemui.",
        ["Recognition is too slow on this computer, so it stopped. You can switch to Windows speech recognition in the speech row in Settings."] =
            "Pengecaman terlalu perlahan dalam komputer ini, jadi pengecaman dihentikan. Anda boleh bertukar kepada pengecaman pertuturan Windows pada baris pertuturan dalam Tetapan.",
        ["Whisper small, running on the processor, offline."] =
            "Whisper small, berjalan pada pemproses, luar talian.",
        ["Windows speech recognition is in use. For better accuracy, download the local speech model; it handles Chinese and English."] =
            "Pengecaman pertuturan Windows sedang digunakan. Untuk ketepatan yang lebih baik, muat turun model pertuturan tempatan, yang mengecam bahasa Cina dan bahasa Inggeris.",
        ["large-v3-turbo is downloaded; no discrete GPU is in use, so small is used."] =
            "large-v3-turbo sudah dimuat turun; tiada GPU berasingan yang digunakan, jadi small digunakan.",
        ["the GPU speech library did not load"] =
            "pustaka pertuturan GPU tidak dapat dimuatkan",
        ["Windows speech recognition is used, as you chose."] =
            "Pengecaman pertuturan Windows digunakan, seperti yang anda pilih.",
        ["Study plan draft: free time before each deadline; leave out or move blocks on the plan page; nothing is written until you confirm."] =
            "Draf pelan belajar: menggunakan masa lapang sebelum setiap tarikh akhir; keluarkan atau alihkan blok pada halaman pelan; tiada apa-apa ditulis sehingga anda mengesahkannya.",
        ["(none)"] =
            "(tiada)",
        ["Due: "] =
            "Tarikh akhir: ",
        ["other"] =
            "lain-lain",
        ["Mon"] =
            "Isn",
        ["Tue"] =
            "Sel",
        ["Wed"] =
            "Rab",
        ["Thu"] =
            "Kha",
        ["Fri"] =
            "Jum",
        ["Sat"] =
            "Sab",
        ["Sun"] =
            "Ahd",
        ["(no time)"] =
            "(tiada masa)",
        ["not submitted"] =
            "belum dihantar",
        ["submitted"] =
            "sudah dihantar",
        ["It was seen in an earlier scan and is missing now. Confirming archives it (it is not deleted)."] =
            "Item ini pernah dilihat dalam bacaan terdahulu dan kini tiada. Jika disahkan, item ini diarkibkan (tidak dipadam).",
        ["It was seen in the previous scan and is missing now. Confirming archives it (it is not deleted); if it comes back, it is proposed again."] =
            "Item ini ada dalam bacaan sebelum ini dan kini tiada. Jika disahkan, item ini diarkibkan (tidak dipadam); jika muncul semula, item ini akan dicadangkan lagi.",
        ["Nothing new to confirm."] =
            "Tiada item baharu untuk disahkan.",
        ["Nothing was read."] =
            "Tiada apa-apa yang dibaca.",
        ["No portal address has been saved."] =
            "Tiada alamat portal disimpan.",
        ["The portal address is not an http(s) address."] =
            "Alamat portal ini bukan alamat http(s).",
        ["Not signed in yet: use \"Sign in\" first."] =
            "Belum log masuk: gunakan \"Log masuk\" dahulu.",
        ["The sign-in has expired: sign in again, then read."] =
            "Log masuk telah tamat tempoh: log masuk semula, kemudian baca.",
        ["The portal could not be reached."] =
            "Portal tidak dapat dihubungi.",
        ["The portal address is not allowed yet."] =
            "Alamat portal belum dibenarkan.",
        ["Pages were read, but no dated event was recognised: the portal's pages may have changed."] =
            "Halaman telah dibaca, tetapi tiada item bertarikh yang dapat dikenal pasti: halaman portal mungkin telah berubah.",
        ["A read is already running; wait for it to finish."] =
            "Satu bacaan sedang berjalan; tunggu sehingga bacaan itu selesai.",
        ["Cancelled; nothing new was added to To confirm."] =
            "Dibatalkan; tiada apa-apa yang baharu ditambah ke Pengesahan.",
        ["The read did not succeed."] =
            "Bacaan tidak berjaya.",
        ["The knowledge base is not attached, so the course file cannot be downloaded."] =
            "Pangkalan pengetahuan tidak disambungkan, jadi fail kursus tidak dapat dimuat turun.",
        ["The card has no file address."] =
            "Kad ini tidak mempunyai alamat fail.",
        ["R0 · raw original"] =
            "R0 · bahan asal",
        ["R1 · raw summary"] =
            "R1 · ringkasan bahan asal",
        ["S · AI notes draft"] =
            "S · draf nota AI",
        ["K · confirmed material"] =
            "K · bahan yang disahkan",
        ["M · confirmed fact"] =
            "M · fakta yang disahkan",
        ["factory default, not loaded in this run"] =
            "lalai kilang, tidak dimuatkan kali ini",
        ["this instance"] =
            "tika semasa",
        ["constant"] =
            "pemalar",
        ["not loaded"] =
            "tidak dimuatkan",
        ["Settings default"] =
            "lalai dalam Tetapan",
        ["default"] =
            "lalai",
        ["not filled in Settings"] =
            "belum diisi dalam Tetapan",
        ["not sent"] =
            "tidak dihantar",
        ["decided by the server"] =
            "ditentukan oleh pelayan",
        ["Trial run: reply with one sentence saying that you understood this prompt."] =
            "Percubaan: balas dengan satu ayat yang menyatakan anda memahami arahan ini.",
        // written elsewhere as a list of both languages (services, what works without a model, cleared answers)
        ["Database and plan"] =
            "Pangkalan data dan pelan",
        ["Read-only files"] =
            "Fail baca sahaja",
        ["Sandbox"] =
            "Kotak pasir",
        ["School pages (read-only)"] =
            "Halaman universiti (baca sahaja)",
        ["System"] =
            "Sistem",
        ["(Cleared together with the text it came from)"] =
            "(Dipadam bersama-sama teks asalnya)",
        ["Calendar: add, change and delete entries yourself on the Calendar page."] =
            "Kalendar: tambah, ubah dan padam entri sendiri di halaman Kalendar.",
        ["Tasks: add tasks, set deadlines and mark them done on the Tasks page."] =
            "Tugas: tambah tugas, tetapkan tarikh akhir dan tandakan selesai di halaman Tugas.",
        ["To confirm: confirm, edit or ignore the proposals already there."] =
            "Pengesahan: sahkan, sunting atau abaikan cadangan yang sudah ada di situ.",
        ["Materials: import files on the Knowledge page, search them by keyword, and open a result's page."] =
            "Bahan: import fail di halaman Rujukan, cari dengan kata kunci, dan buka halaman sesuatu hasil.",
        ["Intensive reading: open a document on the Study page to read it; a scanned PDF is still read from its pictures."] =
            "Bacaan intensif: buka dokumen di halaman Belajar untuk membacanya; PDF yang diimbas masih boleh dibaca melalui gambarnya.",
        ["Reminders: your calendar and tasks remind you as usual."] =
            "Peringatan: kalendar dan tugas anda mengingatkan anda seperti biasa.",
        ["How to use: ask how to use this app, and the guide text itself is shown."] =
            "Cara menggunakan: tanya cara menggunakan aplikasi ini, dan teks asal panduan akan ditunjukkan.",
        // the course version of 12-24, several accounts, evidence across languages
        ["The built-in model's graphics acceleration (Vulkan) could not start on this computer; the graphics driver may be too old or not support it. Turn hardware acceleration off under Settings › Model configuration to run on the CPU, then restart the app."] =
            "Pecutan grafik (Vulkan) bagi model terbina dalam tidak dapat dimulakan dalam komputer ini; pemacu grafik mungkin terlalu lama atau tidak menyokongnya. Matikan pecutan perkakasan di Tetapan › Konfigurasi model supaya model berjalan pada CPU, kemudian mulakan semula aplikasi.",
        ["The built-in model found no graphics card it can use. Turn hardware acceleration off under Settings › Model configuration to run on the CPU."] =
            "Model terbina dalam tidak menemui kad grafik yang boleh digunakan. Matikan pecutan perkakasan di Tetapan › Konfigurasi model supaya model berjalan pada CPU.",
        ["This entry is no longer in your calendar, so nothing was changed. You can ignore this card."] =
            "Entri ini sudah tiada dalam kalendar anda, jadi tiada apa-apa diubah. Anda boleh mengabaikan kad ini.",
        ["This task is no longer there, so nothing was changed. You can ignore this card."] =
            "Tugas ini sudah tiada, jadi tiada apa-apa diubah. Anda boleh mengabaikan kad ini.",
        ["The account in use was removed. The model on this computer answers now."] =
            "Akaun yang sedang digunakan telah dibuang. Model dalam komputer ini yang menjawab sekarang.",
        ["The account in use was removed. No model can answer now."] =
            "Akaun yang sedang digunakan telah dibuang. Tiada model yang dapat menjawab sekarang.",
        ["Not saved, and the accounts did not change: the settings file is in use by another program or cannot be written. Try again in a moment."] =
            "Tidak disimpan, dan akaun tidak berubah: fail tetapan sedang digunakan oleh program lain atau tidak boleh ditulis. Cuba lagi sebentar nanti.",
        ["Your own notes were not changed. To edit or remove one, click it under Notes on the Today page."] =
            "Nota anda sendiri tidak diubah. Untuk menyunting atau membuang satu nota, klik nota itu di bawah Nota pada halaman Hari ini.",
        ["Your own lines were not changed. They are still on the AI notes page. To change or remove them, click \"Edit\" there."] =
            "Baris yang anda tulis sendiri tidak diubah. Semuanya masih ada di halaman Nota AI. Untuk mengubah atau membuangnya, klik \"Sunting\" di situ.",
        ["What should it say? Give it in the same sentence, for example \"Take a note: the second floor of the library has the most sockets\"."] =
            "Apakah yang perlu ditulis? Beritahu dalam ayat yang sama, contohnya \"Catat: soket paling banyak di tingkat dua perpustakaan\".",
        ["It was not written into the notes: saving failed. Say it once more."] =
            "Nota tidak ditulis: berlaku ralat semasa menyimpan. Sebut sekali lagi.",
        ["That looks like a password or an ID number. The notes are not encrypted, so it was not written; to keep it anyway, write it yourself with the plus on the notes card of the Today page."] =
            "Itu kelihatan seperti kata laluan atau nombor pengenalan. Nota tidak disulitkan, jadi maklumat itu tidak ditulis; jika anda tetap mahu menyimpannya, tulis sendiri dengan tanda tambah pada kad nota di halaman Hari ini.",
        ["Daily repeats are not possible yet. Start with one day."] =
            "Pengulangan harian belum boleh dibuat. Mulakan dengan satu hari.",
        ["Which one do you mean? Say its name or its day, and I'll look it up."] =
            "Perkara yang mana satu? Sebut nama atau harinya, dan saya akan mencarinya.",
        ["OK, nothing was put in the calendar. I can't send it for you. Tell me what it should say, and I'll write it for you to copy and send."] =
            "Baik, tiada apa-apa dimasukkan ke dalam kalendar. Saya tidak dapat menghantarnya bagi pihak anda. Beritahu saya apa yang hendak dikatakan, dan saya akan menulisnya supaya anda dapat menyalin dan menghantarnya.",
        ["OK, nothing was put in the calendar. Tell me what you'd like instead."] =
            "Baik, tiada apa-apa dimasukkan ke dalam kalendar. Beritahu saya apa yang anda mahu.",
        ["That did not come out right. Send it again, or say it another way."] =
            "Jawapan kali ini tidak menjadi. Hantar sekali lagi, atau sebut dengan cara lain.",
        ["That button belongs to an earlier answer and no longer works; nothing was changed. What you have not decided yet is under To confirm; confirm or ignore it there."] =
            "Butang itu daripada jawapan terdahulu dan tidak lagi berfungsi; tiada apa-apa diubah. Perkara yang belum anda putuskan ada di Pengesahan; sahkan atau abaikan di situ.",
        ["That is too long for this model to read at once, so there is no answer and nothing was changed. Send it in parts, or choose a larger model in Settings."] =
            "Teks itu terlalu panjang untuk dibaca sekali gus oleh model ini, jadi tiada jawapan dan tiada apa-apa diubah. Hantar sebahagian demi sebahagian, atau pilih model yang lebih besar dalam Tetapan.",
        ["That was too long for this model: it read the beginning and the last lines only, so the middle is not in the answer. You can send it in parts."] =
            "Teks itu terlalu panjang untuk model ini: model hanya membaca bahagian awal dan beberapa baris terakhir, jadi bahagian tengah tiada dalam jawapan. Anda boleh menghantarnya sebahagian demi sebahagian.",
        ["The answer reached the length this model can write at once, so the end is missing. You can ask for it in parts, the beginning first."] =
            "Jawapan telah mencapai had panjang yang dapat ditulis sekali gus oleh model ini, jadi bahagian akhirnya tiada. Anda boleh memintanya sebahagian demi sebahagian, bermula dengan bahagian awal.",
        ["I can't send anything for you, so that is left to you. If it needs writing, tell me what it should say, and I'll write it for you to copy and send."] =
            "Saya tidak dapat menghantar apa-apa bagi pihak anda, jadi anda perlu menghantarnya sendiri. Jika perlu ditulis, beritahu saya apa yang hendak dikatakan, dan saya akan menulisnya supaya anda dapat menyalin dan menghantarnya.",
        ["I can't hand in or submit anything for you, so that is left to you. If you tell me when it is due, I'll put it under To confirm for your calendar."] =
            "Saya tidak dapat menghantar tugasan bagi pihak anda, jadi anda perlu melakukannya sendiri. Jika anda memberitahu saya tarikh akhirnya, saya akan meletakkannya di Pengesahan supaya dapat dimasukkan ke dalam kalendar anda.",
        ["I can't print anything for you, so that is left to you."] =
            "Saya tidak dapat mencetak apa-apa bagi pihak anda, jadi anda perlu melakukannya sendiri.",
        ["I can't make phone calls, so that is left to you. If it helps, I can list what to say first."] =
            "Saya tidak dapat membuat panggilan telefon, jadi anda perlu melakukannya sendiri. Jika mahu, saya boleh menyenaraikan dahulu apa yang hendak dikatakan.",
        ["I can't book, buy or order anything for you, so that is left to you. Once it is booked, tell me the day and time, and I'll put it under To confirm for your calendar."] =
            "Saya tidak dapat menempah, membeli atau memesan apa-apa bagi pihak anda, jadi anda perlu melakukannya sendiri. Selepas ditempah, beritahu saya hari dan masanya, dan saya akan meletakkannya di Pengesahan supaya dapat dimasukkan ke dalam kalendar anda.",
        ["I can't send it for you; you need to send it yourself."] =
            "Saya tidak dapat menghantarnya bagi pihak anda; anda perlu menghantarnya sendiri.",
        ["I can't hand it in for you; you need to do it yourself."] =
            "Saya tidak dapat menghantar tugasan itu bagi pihak anda; anda perlu melakukannya sendiri.",
        ["I can't print it for you; you need to print it yourself."] =
            "Saya tidak dapat mencetaknya bagi pihak anda; anda perlu mencetaknya sendiri.",
        ["I can't make the call for you; you need to call yourself."] =
            "Saya tidak dapat membuat panggilan itu bagi pihak anda; anda perlu menelefon sendiri.",
        ["I can't book or buy it for you; you need to do it yourself."] =
            "Saya tidak dapat menempah atau membelinya bagi pihak anda; anda perlu melakukannya sendiri.",
        ["I can't send, hand in or download anything for you, so that has not been done. You need to do it yourself."] =
            "Saya tidak dapat menghantar, menyerahkan atau memuat turun apa-apa bagi pihak anda, jadi perkara itu belum dilakukan. Anda perlu melakukannya sendiri.",
        [" The picture gives no link. When you have it, paste it under \"Edit\"."] =
            " Tiada pautan dalam gambar ini. Apabila anda mendapat pautan itu, tampalkannya di \"Sunting\".",
        [" No link was given. When you have it, paste it under \"Edit\"."] =
            " Tiada pautan diberikan. Apabila anda mendapat pautan itu, tampalkannya di \"Sunting\".",
        ["I can't do this, and nothing was changed."] =
            "Saya tidak dapat melakukannya, dan tiada apa-apa diubah.",
        ["The words are changed, but the rest did not come out this time. You can ask for it again on its own."] =
            "Perkataannya sudah diubah, tetapi permintaan yang selebihnya tidak berjaya kali ini. Anda boleh memintanya sekali lagi secara berasingan.",
        ["Who is it for, and what should it say? Tell me and I'll write a draft for you to read and send yourself."] =
            "Untuk siapa, dan apakah yang hendak ditulis? Beritahu saya dan saya akan menulis draf supaya anda dapat membaca dan menghantarnya sendiri.",
        ["I can't send it for you. Fill in each ____, read it through, then copy it and send it yourself."] =
            "Saya tidak dapat menghantarnya bagi pihak anda. Isi setiap ____, baca semuanya, kemudian salin dan hantar sendiri.",
        ["I can't send it for you. Read it through, then copy it and send it yourself."] =
            "Saya tidak dapat menghantarnya bagi pihak anda. Baca semuanya, kemudian salin dan hantar sendiri.",
        [" Download the picture text reader (PP-OCRv3) in Settings › Model configuration, and the text in pictures is read on this computer without Ollama."] =
            " Muat turun pembaca teks gambar (PP-OCRv3) di Tetapan › Konfigurasi model, dan teks dalam gambar dapat dibaca dalam komputer ini tanpa Ollama.",
        ["Ollama was not found on this computer"] =
            "Ollama tidak ditemui dalam komputer ini",
        ["There is nothing new on the pages."] =
            "Tiada apa-apa yang baharu pada halaman web.",
        ["Extracted by the app: "] =
            "Diambil oleh aplikasi: ",
        ["it did not work and the reason is not known; try again"] =
            "tidak berjaya dan sebabnya tidak diketahui; cuba lagi",
        ["a secure connection could not be made (a wrong clock or a network that wants a sign-in can cause this)"] =
            "sambungan selamat tidak dapat dibuat (jam yang salah atau rangkaian yang memerlukan log masuk boleh menyebabkannya)",
        ["the connection was lost; check the network"] =
            "sambungan terputus; semak rangkaian",
        ["the file or folder is not there any more"] =
            "fail atau folder itu sudah tiada",
        ["the file or folder may not be read or written"] =
            "anda tidak mempunyai kebenaran untuk membaca atau menulis fail atau folder itu",
        ["another program is using the file"] =
            "program lain sedang menggunakan fail itu",
        ["there is not enough disk space"] =
            "ruang cakera tidak mencukupi",
        ["the content of the file is damaged"] =
            "kandungan fail itu rosak",
        ["a file could not be read or written"] =
            "fail tidak dapat dibaca atau ditulis",
        ["what came back could not be understood"] =
            "apa yang diterima tidak dapat difahami",
        ["the data is in use; try again in a moment"] =
            "data sedang digunakan; cuba lagi sebentar nanti",
        ["the data file is damaged"] =
            "fail data rosak",
        ["the data could not be read or written"] =
            "data tidak dapat dibaca atau ditulis",
        ["there was no answer for too long"] =
            "tiada jawapan selepas menunggu terlalu lama",
        ["there is not enough memory"] =
            "memori tidak mencukupi",
        ["the address was not found: there is no network, or the address is wrong"] =
            "alamat tidak ditemui: tiada rangkaian, atau alamat itu salah",
        ["nothing answers there; it may not be running"] =
            "tiada respons dari alamat itu; perkhidmatannya mungkin tidak berjalan",
        ["too many requests; try again in a while (429)"] =
            "terlalu banyak permintaan; cuba lagi sebentar nanti (429)",
        ["there is not enough memory for this model"] =
            "memori tidak mencukupi untuk model ini",
        ["Ollama does not have this model"] =
            "Ollama tidak mempunyai model ini",
        ["Ollama reported an error"] =
            "Ollama melaporkan ralat",
        ["the built-in model"] =
            "model terbina dalam",
        ["it has no text to read; it may be a scan."] =
            "tiada teks yang boleh dibaca; fail ini mungkin imbasan.",
        ["this kind of file is not supported."] =
            "jenis fail ini tidak disokong.",
        ["the file is too large."] =
            "fail itu terlalu besar.",
        ["the file is not there any more."] =
            "fail itu sudah tiada.",
        ["it may be damaged or protected by a password."] =
            "fail ini mungkin rosak atau dilindungi dengan kata laluan.",
        ["Not read: "] =
            "Tidak dapat dibaca: ",
        ["Another program is holding the settings file, so this time the app uses the settings from the last time it was opened. Close the app and open it again in a while to use the latest ones."] =
            "Program lain sedang menggunakan fail tetapan, jadi kali ini aplikasi menggunakan tetapan daripada kali terakhir aplikasi dibuka. Tutup aplikasi dan buka semula sebentar nanti untuk menggunakan tetapan yang terkini.",
        ["Another program is holding the settings file, so this time the app uses the default settings. Do not change settings now: close the app and open it again in a while to use yours."] =
            "Program lain sedang menggunakan fail tetapan, jadi kali ini aplikasi menggunakan tetapan lalai. Jangan ubah tetapan sekarang: tutup aplikasi dan buka semula sebentar nanti untuk menggunakan tetapan anda.",
        ["This is the folder in use now; nothing was copied."] =
            "Ini folder yang sedang digunakan; tiada apa-apa disalin.",
        ["the data file is read-only"] =
            "fail data hanya boleh dibaca",
        ["the disk is full"] =
            "cakera penuh",
        ["another program is using the data file"] =
            "program lain sedang menggunakan fail data",
        ["Confirm it is done"] =
            "Sahkan tugas ini selesai",
        ["Which one is done?"] =
            "Tugas yang mana satu sudah selesai?",
        [" Is it one of these?"] =
            " Adakah salah satu daripada yang berikut?",
        ["You have no open tasks, so nothing was changed."] =
            "Anda tidak mempunyai tugas yang belum selesai, jadi tiada apa-apa diubah.",
        ["the task still read as open afterwards"] =
            "selepas ditandakan, tugas itu masih dibaca sebagai belum selesai",
        ["I can't arrange it with them for you; you need to do that yourself."] =
            "Saya tidak dapat mengatur janji temu dengan mereka bagi pihak anda; anda perlu melakukannya sendiri.",
        ["I can't arrange a meeting for you, so that is left to you. Once it is set, tell me the date and time: I put it under To confirm, and it goes into the calendar after you confirm."] =
            "Saya tidak dapat mengatur perjumpaan bagi pihak anda, jadi anda perlu melakukannya sendiri. Selepas ditetapkan, beritahu saya tarikh dan masanya: saya akan meletakkannya di Pengesahan, dan perjumpaan itu ditulis ke dalam kalendar selepas anda mengesahkannya.",
        [" To start afresh, press New conversation in the assistant; earlier conversations can be deleted one by one in History."] =
            " Untuk memulakan perbualan baharu, klik Perbualan baharu dalam pembantu; perbualan terdahulu boleh dipadam satu demi satu dalam Sejarah.",
        [" Materials you no longer need can be removed one by one on the Knowledge page."] =
            " Bahan yang tidak diperlukan lagi boleh dibuang satu demi satu di halaman Rujukan.",
        ["The answer above did not look at your plans. They say:"] =
            "Jawapan di atas tidak menyemak jadual anda. Jadual anda menunjukkan:",
        ["No place is noted for it."] =
            "Tempatnya tidak dicatat.",
        ["No place is noted for them."] =
            "Tempatnya tidak dicatat bagi semuanya.",
        [" (still under To confirm, not saved yet)"] =
            " (masih di Pengesahan, belum disimpan)",
        ["Your materials may give the times of classes or exams; ask about one by its name."] =
            "Bahan anda mungkin menyatakan masa kelas atau peperiksaan; tanya tentang bahan itu dengan menyebut namanya.",
        ["I can't do this, and nothing was changed. You can bring it back yourself: open AI notes; the brief, the notes, the draft output and the guidance each have Version history. Pick a version and press Use this version."] =
            "Saya tidak dapat melakukannya, dan tiada apa-apa diubah. Anda boleh mengembalikannya sendiri: buka Nota AI; ringkasan, nota, draf output dan panduan masing-masing mempunyai Sejarah versi. Pilih satu versi dan tekan Gunakan versi ini.",
        ["I can't do this, and nothing was changed. I can't restore or undo things for you, or put them back the way they were. What you can put back yourself is mainly this: calendar entries and tasks you just confirmed have Undo this group, under the recently confirmed ones at the bottom of To confirm; the sections of AI notes have Version history, earlier conversations open from History in the assistant, portal items you set aside have Put back, and a few settings have Restore default. Most other things you changed or deleted, you change back yourself."] =
            "Saya tidak dapat melakukannya, dan tiada apa-apa diubah. Saya tidak dapat memulihkan atau membuat asal sesuatu bagi pihak anda, atau mengembalikannya seperti dahulu. Yang boleh anda kembalikan sendiri terutamanya yang berikut: untuk entri kalendar dan tugas yang baru anda sahkan, gunakan Buat asal kumpulan ini, di bawah senarai yang baru disahkan pada bahagian bawah Pengesahan; bahagian dalam Nota AI mempunyai Sejarah versi, perbualan terdahulu boleh dibuka dari Sejarah dalam pembantu, item portal yang anda ketepikan mempunyai Kembalikan, dan beberapa tetapan mempunyai Pulihkan tetapan lalai. Kebanyakan perkara lain yang anda ubah atau padam perlu anda ubah semula sendiri.",
        ["Confirming marks this task as done and changes nothing else."] =
            "Jika disahkan, tugas ini ditandakan selesai dan tiada apa-apa lagi yang diubah.",
        ["What this mail says was added once and then undone. To add it again, tell me the day, the time and what it is, and I will put it under To confirm."] =
            "Perkara dalam e-mel ini pernah ditambah dan kemudian dibuat asal. Untuk menambahnya semula, beritahu saya hari, masa dan perkaranya, dan saya akan meletakkannya di Pengesahan.",
        ["You ignored what this mail says before. To add it, tell me the day, the time and what it is, and I will put it under To confirm."] =
            "Anda pernah mengabaikan perkara dalam e-mel ini. Untuk menambahnya, beritahu saya hari, masa dan perkaranya, dan saya akan meletakkannya di Pengesahan.",
        ["added to the calendar, then undone"] =
            "ditambah ke kalendar, kemudian dibuat asal",
        ["From the notice you pasted"] =
            "Daripada notis yang anda tampal",
        ["The original entry was not found in your calendar."] =
            "Entri asalnya tidak ditemui dalam kalendar anda.",
        ["This calls something off"] =
            "Ini membatalkan sesuatu",
        ["This puts something off, with no new time yet"] =
            "Ini menangguhkan sesuatu, dan masa baharunya belum ditetapkan",
        ["This gives a new class link"] =
            "Ini memberikan pautan kelas baharu",
        ["This moves something"] =
            "Ini mengubah masa sesuatu",
        ["None of these, add as new"] =
            "Tiada satu pun daripada ini, tambah sebagai baharu",
        ["None of these"] =
            "Tiada satu pun daripada ini",
        ["Write times like 15:00, 1500 or 3pm."] =
            "Tulis masa seperti 15:00, 1500 atau 3pm.",
    };
}
