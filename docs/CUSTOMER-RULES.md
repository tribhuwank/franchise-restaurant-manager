# Rules for selling to customers online

What the law and Google Play ask of the customer website and app, Nepal first, then India, and how the app answers. Checked on 25 December 2026. This is a careful reading by the developer, not a lawyer's advice. "Read" means the rule's own text was read; "reported" means only news or law-firm summaries could be opened.

## Nepal

| Rule | Source | In the app |
|---|---|---|
| Show the business name, address, registration, PAN or VAT, permits, contacts, complaint person and listing number, easy to find | E-Commerce Act 2081, s. 4 (read) | **Who we are** page (`/about`), linked under every page. Head office fills it in at Settings, "Shown to customers", and each outlet's details. Empty lines are left out, never made up |
| Update those details within 48 hours of a change | s. 4(3) (read) | Changes on the Settings page show at once. Somebody has to make them |
| Show what is sold, the final price with tax, delivery charge and time, how to pay, returns and cancelling, before the order | s. 6 (read) | Menu and checkout; **Terms** page (`/terms`) |
| Bill and receipt at once, on paper or electronic | s. 8(3) (read) | Order receipt on the tracking page, to print or save. The tax invoice is separate |
| Goods that don't match: a replacement, or all the money back with tax | s. 10 (read; it has no number of days) | Terms; refunds and complaint pages |
| Refund within 7 days | E-Commerce Directive 2082, cl. 9(3) (reported, four sources agree) | Staff are reminded, customers see the status. 7 days from the cancellation |
| Keep records and complaints at least 5 years | Directive (reported) | Names and numbers stay 6 years (Settings, never under 5). Amounts and invoices are never removed |
| Encrypt passwords, phone numbers, addresses and birth dates | Directive (reported) | **Partly.** Passwords and codes are hashed, traffic uses HTTPS. Phone numbers and addresses are readable in the database: see "Still to do" |
| Payments only through gateways approved by Nepal Rastra Bank | Directive (reported) | eSewa, Khalti, Fonepay. The restaurant must hold its own merchant accounts |
| List the business before selling online, with a privacy policy and a security test report | Act s. 4 and Directive (reported) | Not something the app can do: see "Still to do" |
| Say why personal data is collected, use it only for that | Privacy Act 2075, s. 23 and 26 (read) | **Privacy** page (`/privacy`); a line at sign-up and at checkout |
| Adverts need consent and must name the advertiser and address | Advertisement Act 2076 (reported) | Offer texts go only to people who said yes, carry a stop link, and in Nepal end with the company's name and address. Without those in Settings they are refused |
| Food licence | Food Hygiene and Quality Act 2081 (reported) | A field on each outlet; on receipts and the website |

## India

| Rule | Source | In the app |
|---|---|---|
| Legal name, addresses, customer care and a named grievance officer | E-Commerce Rules 2020, r. 4 (read) | **Who we are** page |
| Acknowledge a complaint within 48 hours, settle it within a month, give it a number to follow | r. 4(5), r. 7 (read) | Every complaint gets its own page at once, with a target time; the Terms promise the rest |
| No ticked-in-advance consent, no cancellation charge | r. 4(8), 4(9) (read) | None used |
| FSSAI number on bills and online | FSSAI orders of 2021 and 2022 | On receipts, the website and the tracking page once filled in |
| Vegetarian mark and allergens online | FSSAI labelling and display rules | On the menu, as head office marks each dish. The menu always says to ask, even when nothing is listed |
| Notice, security, 72-hour breach report, rights, a parent's consent under 18 | DPDP Rules 2025, main duties from 13 May 2027 | Privacy page, 18+ accounts, export and removal at Admin, **Your data** |
| Business texts only from a registered sender (DLT) | TRAI TCCCPR 2018, changed in February 2025 | The staff app warns on the SMS set-up of outlets in India. Leave texts off there until the sender is registered |

## Google Play

- Privacy policy inside the app and in the store: `/privacy`. Account deletion in the app and at `/account#delete`.
- The apps say what location is for before Android asks. Customers: only when they tap. Riders: only during a delivery, with the app open.
- No SMS or call log permissions.
- **Data safety form, customer app:** collects name, phone number, address, precise location (optional), purchase history, messages to the restaurant and a notification id. All for app functionality and account management. Encrypted in transit; people can ask for deletion. Not sold, not used for adverts by others. Payment details go straight to the payment service.
- **Staff app:** the same for staff names, plus precise location for riders and at clock-in, and photos for checklists.

## What is removed, and when

`OldData.cs` runs once a day (`Privacy__CleanHours`, 24; 0 turns it off). The periods are on the Settings page, "Personal data", and the Privacy page reads them from there. **Removing can't be undone**, except from a backup.

| What | When |
|---|---|
| Rider positions | 1 day |
| Sign-in codes | 2 days |
| Expired customer sign-ins | at once |
| Map spot, directions, a rider's reason for finishing elsewhere | 90 days |
| Texts sent, bookings, waiting lists: names, numbers, words | 365 days |
| Names, numbers, addresses on orders, deliveries, gift card sales, catering, complaints | 6 years |
| Amounts, accounts, tax invoices | never by this job |

## If data leaks

1. Pause online orders at every outlet (staff app, Deliveries). Nepal's Directive says to stop trading until it is fixed (reported).
2. Change `JWT_KEY` and the database and payment secrets; that signs everyone out. Keep the logs.
3. Tell the customers affected, in plain words: what happened, what was taken, what to do. In Nepal also tell the public.
4. India: CERT-In, within 6 hours (from memory, check), and from May 2027 the Data Protection Board within 72 hours.
5. Write down what happened and what was changed.

## Still to do, outside the app

- **Ask a lawyer:** the Terms and Privacy drafts; the Directive's own text, above all when the 7 days start; whether the wallet and gift cards need a licence from Nepal Rastra Bank or the Reserve Bank of India; whether the e-commerce rules apply to an Indian outlet selling through a Nepali company; whether customers' data for Nepal may sit on a server in India.
- **Register:** the e-commerce listing in Nepal, food licences for each outlet, a DLT sender in India.
- **Encryption of phone numbers and addresses.** Turn on disk encryption (BitLocker) on the computer that runs the server, and encrypted backups. Encrypting the fields themselves is a separate piece of work, because staff search by phone number.
- **Fill in:** Settings, "Shown to customers"; each outlet's address, tax number and food licence; allergens and the diet mark of each dish.
- **Translations:** a native speaker should read the Nepali and Hindi. The Terms and Privacy pages are in English only until a lawyer has approved the wording.

## Sources

- [E-Commerce Act 2081](https://nepallaws.com), [Privacy Act 2075](https://hmis.gov.np)
- Directive 2082: reports in Ratopati, Karobar Daily, ICT Samachar and Nepalitelecom. The ministry's own page (moics.gov.np) did not open
- Consumer Protection (E-Commerce) Rules 2020; DPDP Rules 2025; TRAI TCCCPR 2018
- Google Play: [user data](https://support.google.com/googleplay/android-developer/answer/10144311), [account deletion](https://support.google.com/googleplay/android-developer/answer/13327111)
