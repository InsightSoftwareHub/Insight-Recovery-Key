<div align="center" dir="rtl">

<img src="app.ico" width="96" alt="أيقونة Insight Recovery Key" />

# Insight Recovery Key

**مركز احترافي خفيف وسريع للقراءة فقط لاسترداد مفاتيح Windows وتراخيص البرامج ومعرفات العتاد**

[![Version](https://img.shields.io/badge/Version-1.4.0-0284C7?style=flat-square)](RELEASE_NOTES.md)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-0E2338?style=flat-square)](#المتطلبات)
[![Framework](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?style=flat-square)](#المزايا-الرئيسية)
[![Privacy](https://img.shields.io/badge/Privacy-100%25%20Local%20Read--Only-16A34A?style=flat-square)](SECURITY.md)

[الموقع الرسمي](https://software.insight-ye.com/ar/software/insight-recovery-key) · [English (README.md)](README.md) · [ملاحظات الإصدار](RELEASE_NOTES.md) · [الدعم](SUPPORT.md) · [الأمان](SECURITY.md)

</div>

---

## نظرة عامة

**Insight Recovery Key** من تطوير **INSIGHT Software** هو تطبيق Windows سريع وخفيف يعمل **للقراءة فقط** لاسترداد وتنظيم وتصدير **مفاتيح منتجات Windows**، **معلومات ترخيص Microsoft Office**، **سيريالات البرامج المثبتة**، **ملفات التراخيص المحلية**، و**أرقام تسلسل العتاد ومعرفات النظام** — مع فصلها تمامًا عن جرد البرامج المثبتة.

على عكس الأدوات التقليدية التي تملأ النتائج بالضوضاء (`true`/`false`/مخلفات `.NET`/معرفات النظام)، يطبق **Insight Recovery Key** قواعد تنقية دقيقة، ويخفي المفاتيح افتراضيًا مع أزرار كشف ونسخ لكل صف، وتصدير بـ 5 صيغ (`HTML`, `XML`, `CSV`, `JSON`, `TXT`) وأتمتة عبر سطر الأوامر (`CLI`).

<div align="center">
<img src="screenshots/dashboard_ar.png" width="880" alt="واجهة Insight Recovery Key العربية" />
</div>

---

## المزايا الرئيسية

### 1. استرداد شامل للمفاتيح والتراخيص
- **مفتاح Windows OEM من البرنامج الثابت**: قراءة `OA3xOriginalProductKey` عبر WMI عند توفره.
- **مفاتيح Microsoft وOffice (`DigitalProductId`)**: فك ترميز `DigitalProductId` الموثق لنظام Windows وOffice.
- **حالة الترخيص والمفتاح الجزئي**: عرض حالة التفعيل وآخر 5 محارف (`PartialProductKey`) لـ Windows وOffice (مثل Office 16 وOffice 24).
- **المسح الذكي لمفاتيح السجل (للقراءة فقط)**: فحص `HKCU\SOFTWARE` و`HKLM\SOFTWARE` (64 و32 بت) عن قيم التراخيص مع تنقية تلقائية للضوضاء وتجميع المصادر المكررة.
- **مكتشف ملفات التراخيص المحلية**: فحص `%ProgramData%` و`%AppData%` و`%LocalAppData%` لاكتشاف ملفات التراخيص (`rarreg.key`, `*.lic`, `license.dat`, `key.txt`, `info.file`, إلخ) دون كسر حماية.
- **مجلدات Windows وملفات `SOFTWARE Hive` غير المتصلة**: قراءة آمنة لملفات السجل غير المتصلة عبر `RegLoadAppKeyW`.

### 2. معرفات العتاد والنظام (`Hardware & System IDs`)
- أرقام تسلسل BIOS واللوحة الأم (`BaseBoard`)
- معرف المعالج (`ProcessorId`) و`System UUID`
- أرقام تسلسل الأقراص الصلبة ووحدات التخزين (`VolumeSerialNumber`)

### 3. واجهة ثنائية اللغة (عربي RTL وإنجليزي LTR)
- عدادات حية في الشريط الجانبي لكل فئة، وبطاقات مؤشرات ملونة.
- إخفاء افتراضي للمفاتيح مع زر عين ونسخ لكل صف، وإخفاء تلقائي عند انتهاء المهلة أو قفل جلسة Windows.
- فتح موقع المصدر مباشرة بالزر الأيمن في `Registry Editor` أو `File Explorer`.
- اختصار `F5` لبدء الفحص أو إعادة الفحص، ومربع تحديد الكل لتسهيل التصدير.

### 4. التصدير وسطر الأوامر (`CLI`)
تصدير النتائج إلى `HTML` (ملون حسب الفئة)، `XML`، `CSV`، `JSON`، و`TXT` (UTF-8):
```bat
InsightRecoveryKey.exe report.html
InsightRecoveryKey.exe report.xml
InsightRecoveryKey.exe report.csv
InsightRecoveryKey.exe report.json
InsightRecoveryKey.exe report.txt
```

---

## الخصوصية وحدود النطاق
- يعمل البرنامج محليًا بالكامل ولا يرسل أي مفاتيح أو تقارير للخارج.
- **لا يتضمن** استخراج كلمات مرور المتصفحات أو البريد أو شبكات `Wi-Fi` أو `Credential Manager` أو أسرار `SAM`/`BitLocker`.
- لا تتم أي اتصالات شبكية إلا عند ضغطك صراحةً على **التحقق من التحديثات** أو **تفعيل الترخيص**.

---

## الروابط الرسمية
- **صفحة المنتج**: [https://software.insight-ye.com/ar/software/insight-recovery-key](https://software.insight-ye.com/ar/software/insight-recovery-key)
- **GitHub**:
  - [https://github.com/InsightSoftwareHub](https://github.com/InsightSoftwareHub)
  - [https://github.com/alarifi](https://github.com/alarifi)
- **التحقق من سلامة الملفات**: راجع بصمات [`SHA256SUMS.txt`](SHA256SUMS.txt).
