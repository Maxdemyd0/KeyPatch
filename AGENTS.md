# AGENTS.md

## Project overview

KeyPatch is a Windows desktop autocorrect utility built with .NET 10. The main application combines WPF for the window with Windows Forms for the notification-area icon and menu. It installs a low-level Windows keyboard hook and injects replacement text through Win32 APIs.

## Repository layout

- `KeyPatch/`: WPF executable, application lifetime, tray UI, correction editor, and packaged assets.
- `KeyPatch.Core/`: platform-neutral models and shared domain code. Keep this project free of Windows-only dependencies.
- `KeyPatch.Windows/`: Windows-specific keyboard hooks, input injection, and native interop.
- `KeyPatch.slnx`: solution entry point.

Keep responsibilities in the narrowest applicable project. The executable may depend on both libraries; `KeyPatch.Windows` may depend on `KeyPatch.Core`; `KeyPatch.Core` must not depend on either Windows project.

## Build and validation

Use a Windows environment with the .NET 10 SDK installed.

```powershell
dotnet restore KeyPatch.slnx
dotnet build KeyPatch.slnx
```

There is currently no automated test project. If behavior changes, build the full solution and manually exercise the affected workflow. For keyboard-hook or injection changes, verify enabled and disabled corrections, delimiters, backspace behavior, capitalization, tray toggling, and clean application exit. State clearly when manual Windows interaction was not available.

## Coding guidelines

- Preserve nullable reference type correctness and existing file-scoped namespace usage.
- Follow the existing C# style: four-space indentation, braces on new lines, explicit access modifiers, and descriptive names.
- Use aliases when WPF and Windows Forms types would otherwise be ambiguous.
- Keep UI work on the WPF dispatcher. Do not enumerate or mutate the UI-bound corrections collection from hook/background threads; use snapshots or another explicit synchronization boundary.
- Keep hook callbacks fast, defensive, and non-blocking. Always pass unhandled input to the next hook, and prevent injected keystrokes from being processed recursively.
- Balance every native resource and event lifecycle: unhook keyboard hooks, dispose tray resources, and make shutdown paths safe to call more than once.
- Check return values from Win32 calls and preserve useful failure context. Do not add empty catch blocks or silently ignore new failures.
- Store user data under the established `%APPDATA%\KeyPatch` location unless a migration is part of the change. Preserve compatibility with existing `corrections.json` files.
- Do not edit generated `bin/`, `obj/`, or IDE metadata under `.vs/`.

## Change discipline

- Inspect `git status` before editing and preserve unrelated user changes.
- Keep changes focused; avoid opportunistic formatting or broad refactors.
- Add tests when introducing logic that can be isolated from WPF or Win32. Prefer placing testable domain behavior in `KeyPatch.Core`.
- When adding a package or project reference, place it in the lowest-level project that actually needs it and verify the dependency direction remains valid.
- Summarize the user-visible impact and list the validation performed when handing off a change.
