# USB Mirror 3.4

ابزار فارسی نمایش و کنترل گوشی اندرویدی از طریق USB در ویندوز ۶۴بیتی.
Designed & Developed by KILLER · @itrel

## ساخت روی ویندوز

۱. .NET 10 SDK را نصب کنید و فرمان زیر را از ریشهٔ پروژه اجرا کنید.

```powershell
dotnet publish ./src/Studio.csproj -c Release -r win-x64 --self-contained true -o ./dist
```

۲. بستهٔ رسمی Windows x64 از scrcpy نسخهٔ 5.0.1 را از https://github.com/Genymobile/scrcpy/releases/tag/v5.0.1 دریافت کنید. فایل‌های داخل بسته را به پوشهٔ `dist/engine` منتقل کنید. فایل‌های adb.exe و scrcpy.exe باید مستقیماً در engine باشند.

۳. فایل‌های فارسی راهنما و مجوزها و فایل settings.json را از packaging به dist کپی کنید. سپس USB Mirror.exe را از dist اجرا کنید. روی گوشی لازم است USB debugging فعال شود و مجوز اتصال رایانه تأیید شود.

۴. برای ساخت نصاب، پس از آماده‌سازی dist، فایل packaging/USB-Mirror-Setup.iss را در Inno Setup 6 کامپایل کنید. نصاب در release ساخته می‌شود.

## مجوز

پیش از انتشار عمومی، مالک پروژه باید مجوز کد USB Mirror را انتخاب و در فایل LICENSE درج کند و شرایط انتشار دارایی‌های برند را مشخص کند. مجوز Vazirmatn در src/assets آمده است. اطلاعیه‌های وابستگی‌ها در packaging قرار دارند. هنگام توزیع فایل اجرایی، شرایط ابزارهای همراه را نیز رعایت کنید.
