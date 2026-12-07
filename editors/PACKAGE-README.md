# AI Circus kit

1. فك الضغط داخل فولدر المشروع، فيظهر فولدر `ai-circus-kit`.
2. افتح المشروع في Claude Code أو Cursor أو Codex وقل للـ Agent:

   ```text
   Read ai-circus-kit/SETUP.md and apply it to this project.
   ```

3. أو شغّله بنفسك من فولدر المشروع (`Claude` أو `Cursor` أو `Codex`):

   ```powershell
   .\ai-circus-kit\install.ps1 -Editor Claude -ProjectKey DEMO
   ```

   لخادم على جهاز آخر أضف `-Server http://<ip>:5080`.

4. افتح محادثة جديدة.

الحزمة تركّب الـ skill والتعليمات وإعداد MCP داخل المشروع. مع `Claude` تركّب أيضاً watcher الرسايل في `.ai-circus/`، ويحتاج Node.js 20+ واتصال بـ npm. الخادم نفسه ليس ضمنها ويجب أن يكون شغالاً.
