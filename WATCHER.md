# Notification watcher: أوامر التشغيل

التشغيل أول مرة: `npm install`. السيرفر لازم يكون شغال.

مفيش project افتراضي: بدّل `<PROJECT>` بمفتاح المشروع (مثلاً `AIAMAZON`).

```powershell
node mcp-watch.js --project=<PROJECT> --agent=default/PO --role=PO --skip-existing
```
```powershell
node mcp-watch.js --project=<PROJECT> --agent=default/BA --role=BA --skip-existing
```
```powershell
node mcp-watch.js --project=<PROJECT> --agent=default/Developer --role=Developer --skip-existing
```
```powershell
node mcp-watch.js --project=<PROJECT> --agent=default/Tester --role=Tester --skip-existing
```
```powershell
node mcp-watch.js --project=<PROJECT> --agent="default/Tech Lead" --role="Tech Lead" --skip-existing
```
```powershell
node mcp-watch.js --project=<PROJECT> --agent=default/Architect --role=Architect --skip-existing
```
```powershell
node mcp-watch.js --project=<PROJECT> --agent=default/PM --role=PM --skip-existing
```
```powershell
node mcp-watch.js --project=<PROJECT> --agent="default/QC Leader" --role="QC Leader" --skip-existing
```

لأي identity تانية: `--agent="<الاسم>" --role="<الدور>"`.

- بيوصل: رسالة لسه متردش عليها، موجهة للـ agent أو للـ role في نفس المشروع.
- مش بيوصل: رسايل المشروع كله، ورسايل الـ agent نفسه.
- `--skip-existing` بيأثر على أول تشغيل بس. بعد كده اللي وصل والـ watcher مقفول بيظهر عند التشغيل.
- كل poll بيتسجل في صفحة Activity (صف لكل صفحة نتائج). عشان كده الـ interval 60 ثانية.
