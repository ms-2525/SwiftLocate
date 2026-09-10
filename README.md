# Explorer Type Search — Updated Documentation Package

This package contains the current product and engineering specification.

## Files

- `BRD.md` — Business Requirements Document
- `TDD.md` — Technical Design Document
- `TEST-STRATEGY.md` — Test Strategy and Test Plan
- `AI-AGENT-INSTRUCTIONS.md` — instructions for the AI coding agent
- `ADR.md` — Architecture Decision Record

## Current baseline

- C#
- .NET 10 LTS
- WPF
- Windows 10/11 x64
- Win32 + Shell COM
- Everything SDK mandatory
- Windows UI Automation
- Microsoft `winapp ui`
- xUnit
- PowerShell

## Important

These documents supersede earlier versions of the project documents.

The application is intentionally small and focused:

> Listary-style Type-to-Search inside Windows File Explorer, using Everything as the mandatory search engine.

The AI agent must test the real end-to-end workflow on Windows and may not declare completion from compilation alone.
