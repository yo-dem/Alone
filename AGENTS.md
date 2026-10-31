# AGENTS.md

Repository instructions for Codex and other coding agents. They are the same as Claude Code's, kept in one place so they cannot drift:

1. Read `CLAUDE.md` (project, commands, where things are, the rules that are easy to break).
2. Read `MEMORIA.md` (the user's standing rules: reply in Italian, commit after every task but never push, how to verify, what must not be proposed again).
3. Before touching an area, read its file in `docs/engine/` (listed in `CLAUDE.md`) and in `docs/decisioni/` (what the user asked and rejected), and update both with your change.

Run `dotnet build` and `dotnet run --project tests/Alone.Checks` before committing.
