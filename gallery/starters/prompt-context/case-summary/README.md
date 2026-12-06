# Case summary context

A support case as Markdown context for an AI assistant (a Copilot, a flow’s AI step or your own model).

- **Instructions** and **Case** are cached sections: they come first and stay the same on every turn of a chat about
  the case, so the model reads them from its prompt cache. `brc_Render` returns them as `CacheablePrefix`; send that
  as its own content block marked for caching, then `TextAfterPrefix`.
- **Previous conversation** lists the case’s emails, oldest first: the latest 10, each cut to 300 tokens and turned
  from HTML into plain text. Under its 2,500-token budget the newest are kept.
- Customer data is fenced in tags (`<case>`, `<message>`), so a customer’s text can’t close a section or pose as
  instructions.

**Budget:** about 1,000 tokens for a typical case, at most about 4,000.

**Data:** the case (number, title, description, priority, status, created on), its customer’s name, and its emails
(direction, created on, description).

**Adapt it:** edit it in Visual mode. Change the instructions and output format for your task. Add the case’s notes
or tasks as another list. Fields stay cached per case: if you add Liquid that changes between calls (today’s date),
the editor warns that it misses the cache.
