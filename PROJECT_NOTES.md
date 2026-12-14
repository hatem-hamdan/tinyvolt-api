# TinyVolt — ملاحظات المشروع (الباك)

اقرأ هذا الملف أول قبل أي تعديل. هو خريطة المشروع كامل: الباك هنا، والفرونت في مستودع `hatem-hamdan/jythg`.

## المشروع باختصار

- متجر صفحة واحدة يبيع **شاحن ميدالية (باور بانك)** في السعودية: `https://nexuvosaudi.shop`
- **التركيز:** النسخة **العربية** + **المنتج الأساسي** (2000 و 4000 mAh) + الدفع **طويق باي** و**عند الاستلام**.
- النسخة الإنجليزية (أمريكا/بريطانيا) و PayPal ومنتج الميني (1500) موجودة في الكود، بس **مو أولوية**. لا تكسرها، ولا تصرف وقت عليها.

## أين يعيش كل شي

| الجزء | المكان | النشر |
|---|---|---|
| الباك (هذا المستودع) | GitHub `hatem-hamdan/tinyvolt-api`، فرع `main` | Render خدمة `tinyvolt-api` (أوهايو، Docker). **أي push على `main` ينشر تلقائياً.** |
| الفرونت | GitHub `hatem-hamdan/jythg`، فرع `Main` | Vercel مشروع `tinyvolt-web`، الدومين `nexuvosaudi.shop` |
| قاعدة البيانات | SQL Server على SmarterASP: `sql5112.site4now.net`، القاعدة `db_ad2375_store4000` | **الخطة المجانية تنتهي 11 فبراير 2027** |
| سكربت بناء القاعدة من الصفر | `TinyVolt-new-database.sql` (أُرسل للمالك، مبني من `Database/*.sql` + `Program.cs`) | |

- الفرونت يرسل كل `/api/*` إلى `https://tinyvolt-api.onrender.com` عن طريق rewrite في `vercel.json`.
- الأسرار في Render (Environment): `ConnectionStrings__TinyVolt`، `Jwt__*`، `Google__ClientId`، `TuwaiqPay__*` (ومنها `WebhookSecret`)، `TikTok__*`، `Email__*`. **لا تكتب أسرار في الكود.** `appsettings.json` فيه قيم تطوير محلي فقط.
- خدمة Render اسمها `jythg` (مشروع MyStore قديم) **موقوفة** عمداً. لا ترجّعها.

## طبقات الباك

- `TinyVolt.Api` — Controllers، `Program.cs` (الإعداد + ترحيل أعمدة القاعدة عند التشغيل)، Middleware.
- `TinyVolt.Business` — كل المنطق في `Services/`، والـ DTOs في `DTOs/`.
- `TinyVolt.DataAccess` — EF Core: `Entities.cs` و `TinyVoltContext.cs`.
- `Database/` — سكربتات SQL القديمة. `Program.cs` يضيف أي عمود ناقص عند كل تشغيل.

## رحلة الطلب

1. **الدفع عند الاستلام:** `POST /api/orders/cod` → `OrderService.CreateCodAsync` → الطلب `Placed` فوراً.
2. **طويق باي:**
   - `POST /api/orders/tuwaiqpay/start` → الطلب `Pending` + فاتورة في طويق → رابط الدفع.
   - العميل يدفع → طويق ترسل webhook إلى `POST /api/webhooks/tuwaiqpay`.
   - `WebhooksController` يتحقق من **السر** (`WebhookSecret`) → `OrderService.MarkTuwaiqPaidAsync` يتحقق أن **المبلغ موجود ويطابق** و**رقم الفاتورة يطابق** → `Placed` + `paid`.
   - `POST /api/orders/tuwaiqpay/confirm` يسأل طويق مباشرة لما يرجع العميل للموقع.
   - مرجع طويق الرسمي: `_tuwaiq/Tuwaiq-Pay-API-Docs.pdf` في جهاز المالك (v1.2). **طويق ما عندهم API للاسترجاع.**
3. **PayPal:** للنسخة الإنجليزية فقط.
4. بعد الطلب: أحداث شراء لـ TikTok و Snap (`TikTokEventsService` و `SnapEventsService`).

## السعر — أهم شي

السعر محسوب في **مكانين**، وأي تعديل لازم يصير في الاثنين:

- **الباك (هو اللي يخصم فعلياً):** `OrderService.BuildAsync` و `SarUnitPrice`. 2000 = **70** ريال، 4000 = **79** ريال، خصم **25** ريال لقطعتين أو أكثر، التوصيل **8** ريال عند الاستلام و**مجاني** مع الدفع الإلكتروني.
- **الفرونت (اللي يشوفه العميل):** `src/data/catalog.js` في `jythg` (`ARABIC_SAR_2000` و `ARABIC_SAR_4000` و `ARABIC_BUNDLE_OFF` و `ARABIC_COD_SHIPPING_SAR`).
- ⚠️ الميني معروف إنه غير متطابق (الفرونت 99، الباك 79). مو أولوية، بس لا توسّع الخطأ.
- الحد الأقصى **10** قطع للصنف (`[Range(1, 10)]` في `OrderDtos`)، والفرونت `ORDER_CAP = 10`.

## مفاهيم لازم تعرفها

- **اللغة تحدد العملة:** عربي = ريال + طويق/استلام. اللغة تتحدد في الفرونت (`i18n.js`) من `?lang=` ثم localStorage ثم الدومين.
- **وضع المتجر:** `main` أو `mini` في جدول `StoreSettings` (المفتاح `Storefront`). الأدمن يبدّله من لوحة التحكم.
- **الضيف:** كل طلبات بدون تسجيل دخول مربوطة بمستخدم واحد `guest@nexuvosaudi.local`. العميل يتتبّع ويرجّع برقم الطلب + الجوال.
- **الأدمن:** `Users.Role = 'Admin'`، وتتغير يدوياً في SQL.
- **حالة الطلب:** `Pending` → `Placed` → `Preparing` → `Shipped` → `Delivered`. الأدمن يغيّرها مع رقم التتبع من `PATCH /api/admin/orders/{orderNumber}` (طلب `Pending` غير مدفوع ما يتعدّل).
- **الاسترجاع:** `POST /api/admin/returns/{n}/refund`. طلبات PayPal ترجع عن طريق PayPal. طلبات طويق والاستلام: الأدمن يرجّع الفلوس **يدوياً** والزر يسجّلها فقط (`ManualRefund`).
- **المخزون غير مفعّل:** `DeductStockAsync` ما يسوي شي، والفرونت يعتبر كل شي متوفر.

## مخاطر معروفة (لا تزيدها)

- `ClientIp` ياخذ الـ IP من هيدر يقدر العميل يزوّره، فحدود الطلبات تنكسر. ما انصلح بعد.
- أرقام "اشتراه 1842" والتقييمات المولّدة في الفرونت (`reviewPools*.js` و `SocialProof`) و"كمية محدودة" الدائمة. المالك ما قرر فيها بعد. **لا تضيف أرقام أو تقييمات وهمية جديدة.**
- `Program.cs` يعدّل القاعدة عند كل تشغيل. أي تغيير فيه لازم يكون آمن للتكرار، و**ما يمسح بيانات أبداً**. (كود `ClearNoiseA` اللي كان يمسح الطلبات انحذف.)

## طريقة الشغل مع المالك

- المالك مبرمج .NET، يفهم الباك، والفرونت أصعب عليه. **اشرح التعديل باختصار قبل ما تسويه.**
- كل تعديل على فرع منفصل، ثم دمج في `main` (Render ينشر تلقائياً). تأكد بعد النشر من `/health` و `/api/products`.
- البناء المحلي: `dotnet build TinyVolt.Api/TinyVolt.Api.csproj -c Release`.

## سجل التعديلات المهمة (ديسمبر 2026)

- نقل قاعدة البيانات لحساب SmarterASP جديد (القديمة انتهت وكانت ترفض الدخول).
- حذف `/api/orders/pending` و `/pending/complete` (كانت تحوّل الطلب لمدفوع بدون تحقق).
- حذف كود `ClearNoiseA` و `ClearVisitCacheA` من `Program.cs`.
- webhook طويق: إجبار وجود المبلغ ومطابقة رقم الفاتورة.
- الأدمن: تعديل حالة الطلب ورقم التتبع.
- الاسترجاع اليدوي لطلبات طويق والاستلام.
