# The AI assistant

The `Assistant` module answers questions about the business's own numbers and drafts texts.

- **Without an AI model** (how it starts) it answers the usual questions itself, straight from the reports: what to do first, sales, dishes, stock, staff, bookings, complaints, royalties and the forecast. These answers come at once, in English, and don't count towards the daily limit.
- **With a model** it also takes free questions, answers in Nepali and Hindi, and drafts texts. It uses free, open models on your own server, so nothing is sent to an AI company and there's nothing to pay for each answer. If the model is down or busy, the reports answer what they can.

## What it does

| Where | What |
|---|---|
| Assistant page, head office | Answers from the franchise and owner reports: sales, dishes, forecast, what needs attention |
| Assistant page, outlet site | The same for the manager's own outlet: to-do list, stock, today's sales |
| Complaints, campaigns, notices | "Draft with AI" fills the text box, in English, Nepali or Hindi |
| Guests & floor | Adds a suggestion under the house rules' answer |

It only reads and suggests. A person always presses Send.

## Limits built in

- **Never allergies.** If the guest has an allergy, or the question mentions one, the model isn't asked. The house rules and the kitchen answer.
- **Only what you may see.** A manager's question is answered from their own outlet's reports.
- **Checks.** Numbers in an answer that aren't in the reports or notes are pointed out, and so is an answer in the wrong language. Comparisons between outlets are worked out by the app, not the model.
- **Private.** Guests' phone numbers and surnames aren't put in the question. The app counts answers but doesn't keep questions or answers.
- **A daily limit** for each restaurant, on the Settings page (200 to start with; 0 switches it off). `AI_DAILY_LIMIT` in `.env` caps every restaurant on the server.
- **One question at a time.** Each restaurant has one place in the queue, so a busy one can't keep the others out. `Ai__AtOnce` raises it for a stronger computer.

Even so, a small model can be wrong. Read before you use it.

## Adding a model

The model needs about 4.5 GB of memory while it works. On a computer that runs the live app with less than about 6 GB free, leave it off: the app would slow down for everyone.

In `deploy/.env`, then `docker compose up -d --build`:

```
COMPOSE_FILE=docker-compose.yml:docker-compose.ai.yml
AI_URL=http://ollama:11434/v1
AI_MODEL=gemma4:e2b
```

If you name the files with `-f` instead, name every one you use, because `-f` overrides `COMPOSE_FILE`. On the laptop that's `docker-compose.yml`, `docker-compose.laptop.yml` and `docker-compose.ai.yml`, in every later update too.

The model is downloaded once (several GB). The Assistant page says when it isn't ready.

## Which model

Tried on 22 December 2026 with llama.cpp on 4 processor cores and no graphics card, with demo data:

| Model | Seconds an answer | Result |
|---|---|---|
| `gemma4:e2b` (Apache 2.0) | 3 to 9 | Good Nepali and Hindi, right currency. Used about 4.5 GB of memory. **Start with this one.** |
| `qwen3.5:4b` (Apache 2.0) | 9 to 32 | Good reasoning, but gave an INR amount as rupees in Nepali |
| `qwen3.5:2b` (Apache 2.0) | 4 to 14 | Not good enough: answered Nepali in Chinese and compared outlets wrongly |

## Hosting it on its own

The assistant can run on a different computer from the rest of the app in two ways:

1. **Only the model elsewhere.** Point `AI_URL` at any server that speaks the `/v1/chat/completions` format: Ollama, llama.cpp or vLLM. Set `AI_KEY` if it needs a key. Ollama has no password, so keep it on a private network.
2. **The module as its own service.** `docker-compose.services.yml` runs `assistant` separately, like every other module: see [HOSTING-MODULES.md](HOSTING-MODULES.md). It needs the database as well as the model.

With [several restaurants](RESTAURANTS.md) on one server, all share the model. Each has its own limit and usage count, on its own Assistant page.

If `AI_URL` points at a company's service, reports and complaint texts go to that company. Check its terms and price first.

## Government rules

Read on 22 December 2026 from published guides, not from a lawyer. Have a local adviser confirm them before you sell this to others.

| Country | What applies | What the app does, and what is left for you |
|---|---|---|
| Nepal | No AI law yet, only a policy. The Individual Privacy Act 2075 applies: collect with consent, use data only for that purpose, don't pass it on without consent | The model runs on your own server, so nothing is passed on. The Privacy page tells customers about the AI. **You:** keep `AI_URL` on your own server |
| India | The Digital Personal Data Protection Rules 2025: notice, security, breach reports and one-year logs start on 13 May 2027. The 2026 labelling rules cover AI pictures, sound and video, not text | The assistant only writes text. **You:** plan the breach and log duties before May 2027 |
| Other countries, Europe included | Not checked | **You:** don't switch the assistant on there until the local rules are checked |

Before you switch it on:

- Have the Privacy page checked. It is still a draft.
- Keep the model in the same country as the restaurant it serves. If one server holds restaurants from several countries, ask an adviser where each one's data must be stored.
- Nepal has separate rules for electronic tax invoices, including where they are stored. The assistant doesn't make invoices, and this guide doesn't cover those rules.

Sources: [Nepal AI policy and privacy law](https://aipolicytracker.org/ai-policy-nepal), [Nepal Privacy Act for businesses](https://nepalgetonline.com/insights/customer-data-privacy-act-nepal-business/), [India data rules timeline](https://legismith.com/dpdp-rules-2025-timeline/), [India labelling rules](https://www.freshfields.com/en/our-thinking/blogs/technology-quotient/india-targets-deepfakes-and-ai-generated-content-key-changes-under-meitys-2026-102mjwn).
