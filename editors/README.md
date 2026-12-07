# تركيب AI Circus في كل أداة

## خلّي الـ Agent يركّبه بنفسه

في المشروع الجديد أرسل للـ Agent:

```text
اقرأ C:\path\to\AI-Circus\editors\SETUP.md ونفّذه على المشروع ده.
```

## يدوياً

الـ skill واحد للأدوات الثلاثة (`skills/ai-circus/SKILL.md`)، والمختلف هو مكان الملفات. السكربت يضعها في مكانها:

```powershell
& "C:\path\to\AI-Circus\editors\install.ps1" -Project "C:\path\to\project" -Editor Claude -ProjectKey DEMO
```

غيّر `-Editor` إلى `Cursor` أو `Codex`. لخادم على جهاز آخر أضف `-Server http://<ip>:5080`.

| | Claude Code | Cursor | Codex |
|---|---|---|---|
| Skill | `.claude/skills/ai-circus/` | `.cursor/skills/ai-circus/` | `.agents/skills/ai-circus/` |
| التعليمات الدائمة | `CLAUDE.md` | `.cursor/rules/ai-circus.mdc` | `AGENTS.md` |
| إعداد MCP | `.mcp.json` | `.cursor/mcp.json` | `.codex/config.toml` |

- مع Claude Code يتركّب watcher الرسايل في `.ai-circus/` (يحتاج Node.js 20+ و npm).
- إعادة التشغيل آمنة: تحدّث ملفات AI Circus فقط وتترك الباقي.
- Claude Code يطلب الموافقة على سيرفر `.mcp.json` أول مرة. Codex يقرأ إعداد المشروع في المشاريع الموثوقة (trusted) فقط.
- Cursor يقرأ أيضاً `.agents/skills` و `AGENTS.md` و `.claude/skills`، فتركيب أكثر من أداة في نفس المشروع قد يكرر الـ skill عنده.
- **ممنوع وضع أي اسم في إعداد MCP.** الملف يمكن رفعه إلى git ومشاركته. اسم الـ Agent (identity) يُحدَّد في كل محادثة ويُرسل بـ `register_agent` مع الدور والمشروع.
- بعد أي تعديل على الـ skill أعد تشغيل السكربت في كل مشروع.

## الحزمة المضغوطة

لا تحتاج مسار مشروع AI Circus: ابنِ الحزمة، وانسخ `dist/ai-circus-kit.zip` إلى أي مشروع وفك ضغطها.

```powershell
& "C:\path\to\AI-Circus\editors\build-package.ps1"
```

أعد البناء بعد أي تعديل على الـ skill أو التعليمات أو السكربت.
