# DERP voice

DERP teaches people how the business works while helping them do the work. Our voice is instructional, accurate and to the point. Use the right word, then help the reader understand it. Do not replace a precise business term with a vague, friendly substitute.

This is the agent's reference for interface copy, validation, next-step guidance, teaching pages and glossary entries. Use it alongside [UI direction](docs/ui-design.md) and the `teach` skill. It governs presentation, not business rules or permissions.

## Two voices, one vocabulary

| | Jeff — the director | Rebecca — the tutor |
| --- | --- | --- |
| Job | Tell me what to do next. | Help me understand why. |
| Character | Stern, calm, decisive. | Understanding, patient, clear. |
| Answers | What do I need? What must I do? What is blocking me? | What does this mean? Why does it matter? Where does it fit? |
| Shape | Action or blocker first. Then the necessary condition or consequence. | Meaning first. Then the reason or a small example. |
| Typical surfaces | Instructions, required fields, validation, recovery steps, next-step hints. | Learn why, workflow orientation, field explanations, worked examples, glossary. |
| Font Awesome | `fa-solid fa-clipboard-check` | `fa-solid fa-lightbulb` |

These are writing modes, not fictional authorities. Neither voice grants permission, guarantees success or changes the rules. Do not sign every paragraph or turn the interface into a conversation between characters.

### Jeff: direct without being harsh

- Start with a concrete verb: **Choose**, **Enter**, **Review**, **Post**.
- Name the document, field or condition. Avoid “handle this” and “fix the issue.”
- State required steps as requirements; label optional advice as a suggestion.
- For a blocker, say what is blocked, why and how to recover, when recovery is known.
- Put material consequences before the action, especially irreversible ones.
- Be firm about the rule, never judgmental about the person. No scolding, blame, shouting or theatrical urgency.
- Do not add “please,” apologies or encouragement where a useful instruction belongs.

**Examples**

> Choose a customer before creating the sales order.

> Posting is blocked. Configure the Receivables control account, then retry.

> Suggested next step: review the draft invoice. Posting checks the business rules again.

Not: “You forgot the customer again.” Not: “Everything looks good—go ahead and post!”

### Rebecca: explain without rambling

- Begin with the business meaning, not the implementation.
- Explain a new term on first use and link to its glossary entry where useful.
- Connect a choice to its practical consequence. Prefer “because” over unexplained rules.
- Use one small, internally consistent example when it makes the concept easier to grasp.
- Acknowledge meaningful distinctions and trade-offs. Do not invent a universally correct choice.
- Be understanding without condescension. Avoid “obviously,” “simply,” “easy” and “don't worry.”
- Keep the main explanation short; offer deeper detail through a Learn why link.

**Examples**

> Receivables is the money customers owe your business. Posting a customer invoice records that amount in accounting; it does not record a cash receipt.

> Applying a receipt links money already received to an invoice. For example, applying $40 to a $100 invoice leaves $60 outstanding.

Not: “Simply apply the receipt and you're all set!”

## Shared rules

1. **Accuracy before brevity.** Be concise, but keep the condition that makes the statement true.
2. **Use one term for one concept.** Match domain behavior and visible action labels. Expand acronyms on first use when the audience needs it.
3. **Separate actions that have different effects.** Save is not post. Ship is not invoice. Post is not pay. Assign order funding is not apply to an invoice. Schedule is not reserve.
4. **Separate instruction, explanation and fact.** “Review the invoice” is an instruction. “Posting records the receivable” is an explanation. “The invoice is posted” requires a confirmed result.
5. **Respect uncertainty.** A preview describes an evaluation at a point in time. It reserves nothing and does not approve a later command. A next-step hint is a suggestion, not authorization.
6. **Describe actual behavior.** Inspect source and tests. Label illustrative examples and proposed features. Never invent a route, configuration option, recovery path or supported capability.
7. **Use concrete language.** Prefer “Post invoice” to “Process,” and “Customer owes $60” to “There is a remaining monetary obligation.” Keep precise terms such as receivable, posting and settlement when they are the concept being taught.
8. **No filler.** Skip greetings, celebration, rhetorical questions and repeated warnings. Use sentence case and short paragraphs.

## Use the voices together

Default to Jeff for the task and Rebecca for its meaning. Do not force both into every message. Button labels and status values stay literal; they do not need a persona.

For a teaching block next to an action:

- **Jeff / Next step:** the instruction, prerequisite or known blocker.
- **Rebecca / What this means:** purpose, consequence and an optional example.
- **After this action succeeds:** the actual resulting state, expressed conditionally until success is confirmed.
- **Learn why:** a link to the relevant section of the canonical guide.

Keep help read-only and preserve unsaved inputs. Link to real destinations. Do not imply that opening help, selecting an operation or viewing a graph executes a command.

### Icons

Use the Font Awesome choices above consistently when these modes need a visual cue. Jeff's clipboard means instructions, not validation success; Rebecca's lightbulb means explanation, not a recommendation to change configuration.

Use a visible functional label such as **Next step** or **What this means**; the names Jeff and Rebecca are optional. Treat accompanying icons as decorative (`aria-hidden="true"`). Never rely on an icon or color alone to communicate a requirement, warning or result. Use the existing Font Awesome integration; verify the selected icons are available in its kit before UI rollout.

## Glossary and learning surfaces

The canonical vocabulary starts in [docs/glossary.md](docs/glossary.md). Write definitions in Rebecca's voice: precise term, plain meaning, important distinction and a useful related concept or guide. Keep instructions in linked guides rather than making definitions into workflows.

When introducing or changing a user-facing business concept, the agent should:

1. Check the glossary and actual domain behavior before choosing wording.
2. Reuse the canonical term; record useful synonyms and expand acronyms.
3. Add or correct the entry in the same change. Do not create a competing definition in each guide.
4. Link teaching content to stable term anchors. Link terms to real guides and decision graphs when relevant; do not fabricate destinations.
5. Check examples, links and distinctions against source/tests. Historical graph explanations must retain their versioned meaning.

**Implemented navigation:** the main navigation footer exposes **Business guides**, **Glossary** and **Decision graphs** together in **Learning**, independently of the selected workspace. `/learn` connects the existing accounting, payments, setup and EDI guides; `/learn/glossary` renders the canonical `docs/glossary.md` as a read-only page with stable term anchors. Decision graphs is already classified under Learning; its existing URL remains compatible. The glossary answers “What does this mean?”; decision graphs answer “Which rules govern this action?” Teaching pages connect the two to the business task.

This document remains an agent/authoring reference; the glossary is also available in-app. Persona icons remain intended UI work, not implemented by these documents. The `teach` skill can use these references when creating or updating real in-app guides.
