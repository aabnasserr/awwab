#!/usr/bin/env python3
"""Builds adhkar.json, the one adhkar file both apps ship.

Wording and counts: hisnmuslim.com (the official Hisn al-Muslim site).
Quran: Tanzil text via alquran.cloud. Evening wording is written out from the book's
"وإذا أمسى قال" notes. The build stops if any wording differs (letters only) from the site,
or if a cited hadith number doesn't contain the dhikr in the hadith collection itself.

Usage: build_adhkar.py <sources folder> <output adhkar.json>
"""
import json, re, sys, unicodedata

SRC, OUT = sys.argv[1], sys.argv[2]
errors = []

def nfc(s):  # one order for shadda + vowel, so replacements match
    return unicodedata.normalize("NFC", s)

def load(name):
    return json.loads(nfc(open(f"{SRC}/{name}", encoding="utf-8-sig").read()), strict=False)

site = {}
for f in ("27.json", "25.json", "28.json"):
    for items in load(f).values():
        for x in items:
            site[x["ID"]] = x["ARABIC_TEXT"]

def letters(s):
    s = s.replace("ﷺ", " صلى الله عليه وسلم ").replace("ٱ", "ا").replace("ـ", "")
    s = re.sub("[\u064b-\u065f\u0670\u06d6-\u06ed\u200e\u200f]", "", s)
    s = re.sub("[أإآ]", "ا", s).replace("ى", "ي").replace("ة", "ه").replace("ؤ", "و").replace("ئ", "ي")
    return re.sub("[^\u0621-\u064a]+", " ", s).split()

# --- Quran -----------------------------------------------------------------
def edition(name):
    return next(e for e in load(name)["data"] if e["edition"]["identifier"] == "quran-simple-enhanced")

DIG = str.maketrans("0123456789", "٠١٢٣٤٥٦٧٨٩")
BASMALA = "بِسْمِ اللَّهِ الرَّحْمَٰنِ الرَّحِيمِ"
def surah(n):
    out = []
    for a in edition(f"surah_{n}.json")["ayahs"]:
        t = a["text"].replace(BASMALA, "").strip()
        out.append(f"{t} ﴿{str(a['numberInSurah']).translate(DIG)}﴾")
    return BASMALA + "\n" + " ".join(out)
def ayah(n):
    return f"{edition(f'ayah_2_{n}.json')['text']} ﴿{str(n).translate(DIG)}﴾"
KURSI, IKHLAS, FALAQ, NAS = ayah(255), surah(112), surah(113), surah(114)
BAQARA_END = ayah(285) + " " + ayah(286)

# --- Site wording, cleaned -------------------------------------------------
FIX = [  # vowel slips and spacing on the site; letters unchanged
    ("نَبَيِّنَا", "نَبِيِّنَا"), ("أَسْتَغيثُ", "أَسْتَغِيثُ"), ("وَنورَهُ", "وَنُورَهُ"), ("وَخَيرَ", "وَخَيْرَ"),
    ("اللَّهُـمَّ", "اللَّهُمَّ"), ("الْيَوْمِ:فَتْحَهُ", "الْيَوْمِ: فَتْحَهُ"), ("عَلَيهِ تَوَكَّلتُ", "عَلَيْهِ تَوَكَّلْتُ"),
    ("الذُّنوبَ", "الذُّنُوبَ"), ("أَصْبَحْنا", "أَصْبَحْنَا"), ("الْمُشرِكِينَ", "الْمُشْرِكِينَ"), ("بَينِ", "بَيْنِ"),
    ("الْحَمدُ", "الْحَمْدُ"), ("السّمَاءِ", "السَّمَاءِ"), ("الشَّيْطانِ", "الشَّيْطَانِ"), ("وَالفَقْرِ", "وَالْفَقْرِ"),
    ("القَبْرِ", "الْقَبْرِ"), ("فَلَيسَ", "فَلَيْسَ"), ("نافِعاً", "نَافِعاً"), ("وَمَلاَئِكَتِكَ", "وَمَلاَئِكَتَكَ"), ("فَإِن أَمْسَكْتَ", "فَإِنْ أَمْسَكْتَ"), ("وَمَحْياهَا", "وَمَحْيَاهَا"),
    ("فارْحَمْهَا", "فَارْحَمْهَا"), ("إِيَّاهُ,", "إِيَّاهُ،"), ("صلى الله عليه وسلم", "ﷺ"),
]
def clean(s):
    s = re.sub(r"\[.*?\]", "", s)
    s = s.replace("((", "").split("))")[0]
    for a, b in FIX: s = s.replace(nfc(a), nfc(b))
    s = re.sub(r"\s+", " ", s).replace(" ،", "،")
    return s.strip(" .")

def evening(n, swaps):
    s = clean(site[n])
    for a, b in swaps:
        a, b = nfc(a), nfc(b)
        if a not in s: errors.append(f"evening {n}: «{a}» not found")
        s = s.replace(a, b)
    return s

EVE = {
    77: [("أَصْبَحْنَا وَأَصْبَحَ", "أَمْسَيْنَا وَأَمْسَى"), ("هَذَا الْيَوْمِ", "هَذِهِ اللَّيْلَةِ"), ("مَا بَعْدَهُ", "مَا بَعْدَهَا")],
    78: [("بِكَ أَصْبَحْنَا، وَبِكَ أَمْسَيْنَا", "بِكَ أَمْسَيْنَا، وَبِكَ أَصْبَحْنَا"), ("النُّشُورُ", "الْمَصِيرُ")],
    80: [("أَصْبَحْتُ", "أَمْسَيْتُ")],
    81: [("أَصْبَحَ", "أَمْسَى")],
    89: [("أَصْبَحْنَا وَأَصْبَحَ", "أَمْسَيْنَا وَأَمْسَى"),
         ("هَذَا الْيَوْمِ: فَتْحَهُ، وَنَصْرَهُ، وَنُورَهُ، وَبَرَكَتَهُ، وَهُدَاهُ", "هَذِهِ اللَّيْلَةِ: فَتْحَهَا، وَنَصْرَهَا، وَنُورَهَا، وَبَرَكَتَهَا، وَهُدَاهَا"),
         ("مَا فِيهِ وَشَرِّ مَا بَعْدَهُ", "مَا فِيهَا وَشَرِّ مَا بَعْدَهَا")],
    90: [("أَصْبَحْنَا", "أَمْسَيْنَا")],
}
# The evening wording as the open Hisn database (Seen-Arabic) has it, to compare letters.
seen = {x["order"]: x["content"] for x in load("seen.json")}
for n, order in {77: 8, 78: 10, 80: 13, 81: 15, 89: 24, 90: 26}.items():
    if letters(evening(n, EVE[n])) != letters(seen[order]):
        errors.append(f"evening {n} differs from the database: {letters(evening(n, EVE[n]))} / {letters(seen[order])}")

# --- Entries ---------------------------------------------------------------
TAHLIL = "لاَ إِلَهَ إِلاَّ اللَّهُ وَحْدَهُ لاَ شَرِيكَ لَهُ، لَهُ الْمُلْكُ وَلَهُ الْحَمْدُ وَهُوَ عَلَى كُلِّ شَيْءٍ قَدِيرٌ"
B, M, D, T, J = "bukhari", "muslim", "abudawud", "tirmidhi", "ibnmajah"
MUAWWIDHAT = dict(virtue="من قالها ثلاث مرات حين يصبح وحين يمسي كفته من كل شيء", source="أبو داود ٥٠٨٢، والترمذي ٣٥٧٥",
                  refs=[(D, 5082, "قل هو الله احد والمعوذتين ثلاث مرات"), (T, 3575, "هو الله احد والمعوذتين ثلاث مرات")])
# hisn number, text (None = the site's), count, where it is said, details
def e(n, sets, count=1, text=None, title=None, virtue="", note="", source="", refs=(), quran=False):
    return dict(hisn=n, sets=sets, count=count, text=text, title=title, virtue=virtue, note=note, source=source, refs=refs, quran=quran)
MOR, EVN, AFT, SLP = "morning", "evening", "afterPrayer", "sleep"
BOTH = [MOR, EVN]

entries = [
    e(75, BOTH, text=KURSI, title="آية الكرسي", quran=True, virtue="من قالها حين يصبح أُجير من الجن حتى يمسي، ومن قالها حين يمسي أُجير منهم حتى يصبح", source="الحاكم ١/٥٦٢، وصححه الألباني في صحيح الترغيب"),
    e(76, BOTH, 3, IKHLAS, "سورة الإخلاص", quran=True, **MUAWWIDHAT),
    e(76, BOTH, 3, FALAQ, "سورة الفلق", quran=True, **MUAWWIDHAT),
    e(76, BOTH, 3, NAS, "سورة الناس", quran=True, **MUAWWIDHAT),
    e(77, BOTH, source="مسلم ٢٧٢٣", refs=[(M, 2723, "الملك لله والحمد لله لا إله إلا الله وحده رب أعوذ بك من الكسل وسوء الكبر")]),
    e(78, BOTH, source="الترمذي ٣٣٩١", refs=[(T, 3391, None)]),
    e(79, BOTH, title="سيد الاستغفار", virtue="من قالها موقناً بها حين يمسي فمات من ليلته دخل الجنة، وكذلك إذا أصبح", source="البخاري ٦٣٠٦", refs=[(B, 6306, None)]),
    e(80, BOTH, 4, virtue="من قالها حين يصبح أو يمسي أربع مرات أعتقه الله من النار", source="أبو داود ٥٠٦٩، وحسّن ابن باز إسناده", refs=[(D, 5069, None)]),
    e(81, BOTH, virtue="من قالها حين يصبح فقد أدى شكر يومه، ومن قالها حين يمسي فقد أدى شكر ليلته", source="أبو داود ٥٠٧٣، وحسّن ابن باز إسناده", refs=[(D, 5073, None)]),
    e(82, BOTH, 3, source="أبو داود ٥٠٩٠، وحسّن ابن باز إسناده", refs=[(D, 5090, None)]),
    e(83, BOTH, 7, virtue="من قالها حين يصبح وحين يمسي سبع مرات كفاه الله ما أهمه من أمر الدنيا والآخرة", source="أبو داود ٥٠٨١ موقوفاً، وابن السني ٧١", refs=[(D, 5081, None)]),
    e(84, BOTH, source="أبو داود ٥٠٧٤، وابن ماجه ٣٨٧١", refs=[(D, 5074, None), (J, 3871, None)]),
    e(85, BOTH, source="الترمذي ٣٣٩٢، وأبو داود ٥٠٦٧", refs=[(T, 3392, "عالم الغيب والشهادة فاطر السموات والأرض رب كل شيء ومليكه أعوذ بك من شر نفسي"), (D, 5067, "عالم الغيب والشهادة فاطر السموات والأرض أعوذ بك من شر نفسي")]),
    e(86, BOTH, 3, virtue="من قالها ثلاثاً إذا أصبح وثلاثاً إذا أمسى لم يضره شيء", source="أبو داود ٥٠٨٨، والترمذي ٣٣٨٨", refs=[(D, 5088, None), (T, 3388, None)]),
    e(87, BOTH, 3, virtue="من قالها ثلاثاً حين يصبح وحين يمسي كان حقاً على الله أن يرضيه يوم القيامة", source="الترمذي ٣٣٨٩، وأبو داود ٥٠٧٢", refs=[(T, 3389, "رضيت بالله ربا وبالاسلام دينا وبمحمد نبيا"), (D, 5072, "بالله ربا وبالاسلام دينا وبمحمد")]),
    e(88, BOTH, source="الحاكم ١/٥٤٥ وصححه، ووافقه الذهبي"),
    e(89, BOTH, source="أبو داود ٥٠٨٤", refs=[(D, 5084, "اصبحنا واصبح الملك لله رب العالمين خير هذا اليوم فتحه ونصره ونوره وبركته وهداه")]),
    e(90, BOTH, source="أحمد ١٥٣٦٠، وصحيح الجامع ٤/٢٠٩"),
    e(92, BOTH, 10, note="أو مرة واحدة عند الكسل", source="النسائي في عمل اليوم والليلة ٢٤، وأبو داود ٥٠٧٧", refs=[(D, 5077, None)]),
    e(91, BOTH, 100, virtue="من قالها مائة مرة حين يصبح وحين يمسي لم يأت أحد يوم القيامة بأفضل مما جاء به، إلا أحد قال مثل ما قال أو زاد", source="مسلم ٢٦٩٢", refs=[(M, 2692, None)]),
    e(93, [MOR], 100, virtue="كانت له عدل عشر رقاب، وكتب له مائة حسنة، ومحيت عنه مائة سيئة، وكانت له حرزاً من الشيطان يومه ذلك حتى يمسي", source="البخاري ٣٢٩٣، ومسلم ٢٦٩١", refs=[(B, 3293, None), (M, 2691, None)]),
    e(94, [MOR], 3, source="مسلم ٢٧٢٦", refs=[(M, 2726, None)]),
    e(95, [MOR], source="ابن ماجه ٩٢٥", refs=[(J, 925, None)]),
    e(96, [MOR], 100, note="في اليوم كله", source="البخاري ٦٣٠٧، ومسلم ٢٧٠٢", refs=[(B, 6307, "استغفر الله واتوب اليه"), (M, 2702, "استغفر الله في اليوم مائه مره")]),
    e(97, [EVN], 3, virtue="من قالها حين يمسي ثلاث مرات لم تضره حُمَة تلك الليلة", source="أحمد ٧٨٩٨، والنسائي في عمل اليوم والليلة ٥٩٠"),
    e(98, BOTH, 10, virtue="من صلى عليّ حين يصبح عشراً وحين يمسي عشراً أدركته شفاعتي يوم القيامة", source="الطبراني، مجمع الزوائد ١٠/١٢٠"),

    e(66, [AFT], 3, "أَسْتَغْفِرُ اللَّهَ", source="مسلم ٥٩١", refs=[(M, 591, "استغفر الله")]),
    e(66, [AFT], 1, "اللَّهُمَّ أَنْتَ السَّلاَمُ، وَمِنْكَ السَّلاَمُ، تَبَارَكْتَ يَا ذَا الْجَلاَلِ وَالْإِكْرَامِ", source="مسلم ٥٩١", refs=[(M, 591, "اللهم انت السلام ومنك السلام تباركت")]),
    e(67, [AFT], source="البخاري ٨٤٤، ومسلم ٥٩٣", refs=[(B, 844, "لا مانع لما اعطيت ولا معطي لما منعت ولا ينفع ذا الجد منك الجد"), (M, 593, "لا مانع لما اعطيت ولا معطي لما منعت ولا ينفع ذا الجد منك الجد")]),
    e(68, [AFT], source="مسلم ٥٩٤", refs=[(M, 594, None)]),
    e(69, [AFT], 33, "سُبْحَانَ اللَّهِ", source="مسلم ٥٩٧", refs=[(M, 597, "سبح الله في دبر كل صلاه ثلاثا وثلاثين")]),
    e(69, [AFT], 33, "الْحَمْدُ لِلَّهِ", source="مسلم ٥٩٧", refs=[(M, 597, "وحمد الله ثلاثا وثلاثين")]),
    e(69, [AFT], 33, "اللَّهُ أَكْبَرُ", source="مسلم ٥٩٧", refs=[(M, 597, "وكبر الله ثلاثا وثلاثين")]),
    e(69, [AFT], 1, TAHLIL, virtue="من قال ذلك دبر كل صلاة غُفرت خطاياه وإن كانت مثل زبد البحر", source="مسلم ٥٩٧", refs=[(M, 597, "تمام المائه لا اله الا الله وحده لا شريك له غفرت خطاياه")]),
    e(71, [AFT], text=KURSI, title="آية الكرسي", quran=True, virtue="من قرأها دبر كل صلاة لم يمنعه من دخول الجنة إلا أن يموت", source="النسائي في عمل اليوم والليلة ١٠٠"),
    e(70, [AFT], text=IKHLAS, title="سورة الإخلاص", quran=True, source="أبو داود ١٥٢٣", refs=[(D, 1523, "بالمعوذات دبر كل صلاه")]),
    e(70, [AFT], text=FALAQ, title="سورة الفلق", quran=True, source="أبو داود ١٥٢٣", refs=[(D, 1523, "بالمعوذات دبر كل صلاه")]),
    e(70, [AFT], text=NAS, title="سورة الناس", quran=True, source="أبو داود ١٥٢٣", refs=[(D, 1523, "بالمعوذات دبر كل صلاه")]),
    e(72, [AFT], 10, note="بعد المغرب والفجر", source="الترمذي ٣٤٧٤", refs=[(T, 3474, None)]),
    e(73, [AFT], note="بعد الفجر", source="ابن ماجه ٩٢٥", refs=[(J, 925, None)]),

    *[e(99, [SLP], 3, t, n, quran=True, note="يجمع كفيه وينفث فيهما ويقرأ، ثم يمسح بهما ما استطاع من جسده", source="البخاري ٥٠١٧",
        refs=[(B, 5017, "جمع كفيه ثم نفث فيهما فقرا فيهما قل هو الله احد ثلاث مرات")]) for t, n in ((IKHLAS, "سورة الإخلاص"), (FALAQ, "سورة الفلق"), (NAS, "سورة الناس"))],
    e(100, [SLP], text=KURSI, title="آية الكرسي", quran=True, virtue="من قرأها إذا أوى إلى فراشه لم يزل عليه من الله حافظ، ولا يقربه شيطان حتى يصبح", source="البخاري ٢٣١١", refs=[(B, 2311, "ايه الكرسي حافظ ولا يقربك شيطان حتي تصبح")]),
    e(101, [SLP], text=BAQARA_END, title="خواتيم سورة البقرة", quran=True, virtue="من قرأهما في ليلة كفتاه", source="البخاري ٥٠٠٩، ومسلم ٨٠٧", refs=[(B, 5009, "بالايتين من اخر سوره البقره في ليله كفتاه"), (M, 807, "من اخر سوره البقره في ليله كفتاه")]),
    e(102, [SLP], source="البخاري ٦٣٢٠، ومسلم ٢٧١٤", refs=[(B, 6320, "رب وضعت جنبي وبك ارفعه ان امسكت نفسي فارحمها وان ارسلتها فاحفظها"), (M, 2714, "وضعت جنبي وبك ارفعه ان امسكت نفسي ارسلتها فاحفظها")]),
    e(103, [SLP], source="مسلم ٢٧١٢", refs=[(M, 2712, None)]),
    e(104, [SLP], source="أبو داود ٥٠٤٥، والترمذي ٣٣٩٨", refs=[(D, 5045, None), (T, 3398, "اللهم قني عذابك يوم عبادك")]),
    e(105, [SLP], source="البخاري ٦٣٢٤، ومسلم ٢٧١١", refs=[(B, 6324, "باسمك اللهم اموت واحيا"), (M, 2711, "باسمك احيا وباسمك اموت")]),
    e(106, [SLP], 33, "سُبْحَانَ اللَّهِ", virtue="من قال ذلك عندما يأوي إلى فراشه كان خيراً له من خادم", source="البخاري ٣٧٠٥، ومسلم ٢٧٢٧", refs=[(B, 3705, "ثلاثا وثلاثين خادم"), (M, 2727, "ثلاثا وثلاثين خادم")]),
    e(106, [SLP], 33, "الْحَمْدُ لِلَّهِ", source="البخاري ٣٧٠٥، ومسلم ٢٧٢٧", refs=[(B, 3705, "ثلاثا وثلاثين خادم")]),
    e(106, [SLP], 34, "اللَّهُ أَكْبَرُ", source="البخاري ٣٧٠٥، ومسلم ٢٧٢٧", refs=[(B, 3705, "اربعا وثلاثين خادم")]),
    e(107, [SLP], source="مسلم ٢٧١٣", refs=[(M, 2713, None)]),
    e(108, [SLP], source="مسلم ٢٧١٥", refs=[(M, 2715, None)]),
    e(109, [SLP], source="الترمذي ٣٣٩٢، وأبو داود ٥٠٦٧", refs=[(T, 3392, "عالم الغيب والشهاده فاطر السموات والارض اعوذ بك من شر نفسي")]),
    e(111, [SLP], virtue="فإن متَّ متَّ على الفطرة", source="البخاري ٦٣١٣، ومسلم ٢٧١٠", refs=[(B, 6313, "اسلمت نفسي اليك وفوضت امري اليك رغبه ورهبه اليك لا ملجا ولا منجا منك الا اليك"), (M, 2710, "اسلمت نفسي اليك وفوضت امري اليك رغبه ورهبه اليك لا ملجا ولا منجا منك الا اليك")]),
]

# --- Check the cited numbers, and mark the ones graders disagree on --------
books, grades = {}, {}
for b in (B, M, D, T, J):
    for h in load(f"h_{b}.json")["hadiths"]:
        key = (b, int(float(h.get("arabicnumber", 0) if b == M else h["hadithnumber"])))
        books.setdefault(key, set()).update(letters(h["text"]))
        grades.setdefault(key, []).extend(g["grade"] for g in h.get("grades", []))
WEAK = re.compile(r"da.?if|mawdu|munkar|weak", re.I)

out, seen_ids = [], set()
for x in entries:
    base = nfc(x["text"] or clean(site[x["hisn"]]))
    # The bundled wording must appear in the site's entry, letter for letter.
    if not x["quran"]:
        a, b = " ".join(letters(base)), " ".join(letters(re.sub(r"\[.*?\]", "", site[x["hisn"]])))
        if a not in b: errors.append(f"{x['hisn']}: wording not on the site: {a}")
    else:
        # Same words, apart from two spelling habits of the site: "السموات"/"يؤوده", and a split "وَ النَّاسِ".
        site_words = letters(re.sub(r"(\s)وَ\s", r"\1وَ", site[x["hisn"]]))
        for w in letters(base):
            if w not in site_words and w.replace("السماوات", "السموات").replace("ييوده", "يووده") not in site_words:
                errors.append(f"{x['hisn']}: Quran word «{w}» not on the site")
    disputed = False
    for b, n, probe in x["refs"]:
        words = {w for w in letters(probe or base) if len(w) > 2}
        hit = len(words & books.get((b, n), set())) / len(words)
        if hit < 0.75: errors.append(f"{x['hisn']} → {b} {n}: only {hit:.0%}, missing {words - books.get((b, n), set())}")
        if any(WEAK.search(g) for g in grades.get((b, n), [])): disputed = True
    if x["hisn"] == 98: disputed = True  # the book's own takhrij lists it in ضعيف الترغيب
    # One entry per wording, so progress and counts are kept separately.
    for s in ([[MOR], [EVN]] if x["hisn"] in EVE else [x["sets"]]):
        text = evening(x["hisn"], EVE[x["hisn"]]) if s == [EVN] and x["hisn"] in EVE else base
        i, key = 0, f"{x['hisn']}"
        while key in seen_ids: i += 1; key = f"{x['hisn']}-{i}"
        seen_ids.add(key)
        out.append(dict(id=key, hisn=x["hisn"], sets=s, title=x["title"] or "", text=text, count=x["count"], quran=x["quran"],
                        virtue=x["virtue"], note=x["note"], source=x["source"], disputed=disputed))

if errors:
    print("\n".join("✗ " + m for m in errors)); sys.exit(1)
json.dump(dict(source="حصن المسلم", site="https://www.hisnmuslim.com", items=out), open(OUT, "w"), ensure_ascii=False, indent=1)
for s in (MOR, EVN, AFT, SLP):
    l = [o for o in out if s in o["sets"]]
    print(s, len(l), "disputed:", [o["id"] for o in l if o["disputed"]])
