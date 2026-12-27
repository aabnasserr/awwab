<div align="center">
<img src="assets/logo.png" width="112" alt="لوجو أوّاب">

# أوّاب · Awwab

مواقيت الصلاة والأذان والأذكار، للماك والويندوز. بيظهر في وقته بس.

**[تحميل آخر إصدار](https://github.com/aabnasserr/awwab/releases/latest)** · [English](#english)

<img src="docs/peek.png" width="560" alt="لوحة المواعيد: الصلاة الجاية ومواعيد اليوم والأذكار والقبلة">
</div>

<div dir="rtl">

## بيعمل إيه

- **الأذان** في وقته من فوق الشاشة، وبيقف بعد الشهادتين (أو كامل لو تحب). ٩ مؤذنين تختار منهم، أو ملف من عندك.
- **الإقامة** بصوتها وعدّاد قبلها بـ ٥ دقايق، وكل صلاة ليها مدتها.
- **تذكير** قبل ما وقت الصلاة يخلص بـ ٨ دقايق لو لسه ما علّمتش إنك صلّيت. تقدر تغيّر المدة أو تقفله.
- **المواعيد** تلقائية حسب مكانك وطريقة حساب بلدك، أو تعدّلها بنفسك عشان تطابق مسجدك.
- **الأذكار**: الصباح والمساء وبعد الصلاة والنوم في لوحة من جنب الشاشة، بعدّاد ومصدر تحت كل ذكر. بتفتح بـ `⌃⌥A` على الماك و`Ctrl+Alt+A` على الويندوز.
- التاريخ الهجري، والقبلة، وأيام الصيام.
- ودّي الماوس لأعلى نص الشاشة عشان تشوف مواعيد اليوم، واضغط على الصلاة عشان تعلّم إنك صلّيتها.

<p align="center"><img src="docs/reminder.png" width="560" alt="تذكير: لسه ما صلّيتش الظهر؟"></p>

<p align="center"><img src="docs/adhkar.png" height="520" alt="لوحة أذكار الصباح"> <img src="docs/settings.png" height="520" alt="اختيار المؤذن من الإعدادات"></p>

## التثبيت

التطبيق مجاني ومش متوقّع رقميًا، فالنظام بيحذّرك أول مرة.

**الماك** (macOS 14 أو أحدث): افتح `Awwab-mac.dmg` واسحب Awwab على Applications وافتحه. لما يطلع التحذير، روح System Settings ← Privacy & Security ودوس **Open Anyway**.

**الويندوز** (10 أو 11): شغّل `Awwab-windows.exe` وهيتثبت لوحده. لو ظهرت شاشة SmartScreen، دوس **More info** وبعدها **Run anyway**.

أول تشغيل محتاج نت عشان ينزّل صوت الأذان. مكانك بيتحفظ على جهازك، وعلى الماك اسم المدينة بييجي من خدمة الخرائط بتاعة Apple.

## المصادر

- الأذكار وتخريجها من [حصن المسلم](https://www.hisnmuslim.com)، والروابط على [sunnah.com](https://sunnah.com/hisn)، والفضائل من [Morning-And-Evening-Adhkar-DB](https://github.com/Seen-Arabic/Morning-And-Evening-Adhkar-DB) (رخصة MIT).
- الآيات من نص [Tanzil](https://tanzil.net) عن طريق [alquran.cloud](https://alquran.cloud).
- الأذكار اللي في إسنادها خلاف مكتوب عليها كده، وتقدر تخفيها.
- تسجيلات الأذان مش في الـ repo ولا جوه التطبيق. التطبيق بينزّلها من صفحاتها على [archive.org](https://archive.org)، والروابط في [`data/muezzins.json`](data/muezzins.json).
- المواقيت حساب فلكي ([praytimes.org](https://praytimes.org))، وممكن تفرق دقيقة أو اتنين عن تقويم بلدك.

لو لقيت غلطة في ذكر أو معاد، افتح [Issue](https://github.com/aabnasserr/awwab/issues).

</div>

## English

Awwab (أوّاب, "one who keeps returning to God") shows prayer times, plays the adhan and iqama, reminds you before a prayer's time runs out, and keeps the daily adhkar one shortcut away. The interface is in Arabic. It stays hidden until it is time, or until you push the pointer to the top-center of the screen.

The apps are not code-signed. On macOS allow it under System Settings → Privacy & Security → **Open Anyway**; on Windows choose **More info → Run anyway**.

### Build

```bash
./build_app.sh --install                             # Mac, Command Line Tools are enough
dotnet publish windows/Awwab -c Release -o publish   # Windows, .NET 10 SDK
```

- `Sources/` is the Mac app (Swift), `windows/Awwab/` the Windows app (C#, WPF), and `data/` what they share.
- `data/build_adhkar.py` rebuilds the adhkar and checks them against the sources.
- `scripts/make_icons.swift` draws the logo and every icon.
- Pushing a `v*` tag builds both apps and publishes a release.

The code is under the [MIT license](LICENSE); the texts belong to the sources above.
