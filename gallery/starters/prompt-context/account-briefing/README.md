# Account briefing context

An account as Markdown context for an AI assistant preparing a meeting: the account’s facts, its contacts and its open
tasks, with instructions and an output format.

- **Instructions** and **Account** are cached sections, the same on every call about the account.
- **Contacts** and **Open tasks** are lists, each fenced in its own tag and cut to 600 tokens.

**Budget:** about 600 tokens for a typical account, at most about 3,000.

**Data:** the same as the Account summary starter: the account, its primary contact and owner, its contacts and its
open tasks.

**Adapt it:** edit it in Visual mode. Add open cases or opportunities as lists in the Data tab, then as sections.
