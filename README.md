# Fleetly: car rental for agencies, from the first car to the last invoice

An agency opens its account alone, adds its cars and gets its own storefront. Customers see the cars that are really free, book, pay half or everything by bank transfer or at the desk, and read their contract before they come. The agency hands over the keys, follows its cars on a map, takes them back, repairs them and knows what each car earns.

**[Illustrated user guide (in French)](https://makkesamine.github.io/Fleetly/guide/)**, 66 pictures from opening an agency to closing a rental. It is also in this repository: open `guide/index.html`.

> Personal project. The agencies, people and amounts of the demonstration are invented, and the positions of the cars are simulated. The interface is in French and English.

| Home page | An agency's storefront |
|---|---|
| ![Home page with the search](guide/images/en-home.webp) | ![Storefront where the dates are placed on a road](guide/images/en-storefront.webp) |

| Today at the agency | Calendar |
|---|---|
| ![Departures, returns and requests of the day](guide/images/en-today.webp) | ![Calendar of the cars](guide/images/en-calendar.webp) |

| Contract, filled in with a live preview | Live map (simulated positions) |
|---|---|
| ![Contract and its preview](guide/images/en-contract.webp) | ![Map of the cars](guide/images/en-map.webp) |

| Payments | Dashboard |
|---|---|
| ![Amounts to receive and to give back](guide/images/en-payments.webp) | ![Result of the month](guide/images/en-dashboard.webp) |

## The problem
A small rental agency works with a notebook, a spreadsheet and phone calls. Two customers get the same car, a breakdown on Friday spoils Saturday's rentals, an insurance paper expires unnoticed, and nobody knows which car makes money. Fleetly puts the booking, the contract, the money and the workshop on one calendar, so each one knows what the others do.

## A rental, step by step
1. **The agency opens** in three steps: an account, a 6-digit code received by e-mail, the agency's details. No command, no administrator to ask.
2. It sets its hours, prices and bank account, adds its cars and their four papers, and invites its team by e-mail.
3. **A customer books.** The car is held for 48 hours while they pay half or everything, by bank transfer or at the agency.
4. The agency records the money. The reservation is confirmed, the invoice is issued and the customer gets an e-mail.
5. The contract is filled in with a live preview, printed or sent as a private link.
6. **Keys out:** odometer, fuel, marks on a drawing of the car, deposit, signature on the screen or on paper.
7. During the rental: extension, late return or another car, each with its signed amendment.
8. **Keys back:** missing fuel, late days, new damage with a photo, and what is kept from the deposit.
9. A damage opens a file that blocks the car until it is repaired; its cost joins the expenses of that car.
10. The dashboard shows what is left at the end of the month, car by car.

## Features
- **Booking:** real availability at 30-minute precision, 1 hour to 90 days, prices by category, season and day of the week, minimum age and licence seniority, a preparation time between two rentals
- **Money without a card:** half or full payment, bank details shown only to a customer who has something to pay, announced transfers, refunds computed by the cancellation rule, corrections written as opposite lines, a register by payment method
- **Documents:** numbered contracts, amendments, invoices and credit notes in PDF, frozen once issued, each with its SHA-256 fingerprint
- **Messages:** 16 automatic e-mails in the customer's language (request, confirmation, contract, reminders, late return, refund, thanks), one click to send the same words on WhatsApp, or automatic sending through the WhatsApp Cloud API
- **Breakdowns:** when a car is blocked, a replacement is proposed for each affected customer and everything is changed in one operation
- **Fleet:** papers with expiry alerts, service plans by distance and by date, damage files, workshop
- **Tracking:** live positions, routes, speed and zone alerts
- **Team:** administrators and employees, invitations by e-mail, a journal of who did what
- **Accounts:** e-mail confirmed by a code, forgotten password, picture, account deletion

## Architecture

```mermaid
flowchart LR
  browser[Angular 22] -- HTTPS --> nginx[nginx]
  nginx --> api[API<br/>.NET 10, one module per subject]
  api -- limited role, one agency at a time --> pg[(PostgreSQL 18<br/>+ PostGIS)]
  api -- live updates --> browser
  api -- messages kept in the database first --> mail[SMTP server] & wa[WhatsApp Cloud API]
  gps[GPS boxes<br/>or simulator] -- positions, a key per agency --> api
  migrate[Migrator<br/>tables and demo data] -- owner role, then stops --> pg
```

One API and one database, on purpose: booking, contracts, payments and repairs change together, so they share a transaction.

| Question | Choice |
|---|---|
| What makes a double rental impossible? | An exclusion constraint in PostgreSQL on the car and the period, preparation time included. Workshop stays live in the same table. If the code is wrong, the database refuses. |
| Can an agency see another one's data? | No: row-level security on every table of an agency. The API connects with a role that cannot bypass it nor create a table. |
| Two people act on the same car at once? | The car's row is locked first. Each request carries an idempotency key, so a double click books once. |
| Can a signed contract change? | No: database triggers refuse it. A change is an amendment with its own number. |
| Are numbers continuous? | Yes, a counter per agency and per year, taken in the transaction that writes the document. |
| Can a message be lost, or sent for a cancelled operation? | It is written in the same transaction as the operation, then sent and retried by a background task. |
| How is money stored? | As whole millimes (the dinar has three decimals), never as floating-point numbers. |
| How is a session protected? | HttpOnly cookie, antiforgery token, hashed passwords, attempts limited by address and by account, keys encrypted with a certificate kept outside the database. |
| Why no online card payment? | Agencies here are paid by transfer or at the desk. Fleetly records real money instead of simulating a bank. |

## Tunisian rules built in
The rates have dates, so a new law is a new line and old documents keep theirs.

| Rule | Source |
|---|---|
| VAT 19 %, invoice contents, continuous numbering | VAT code, articles 7 and 18 |
| Levy of 2 dinars per car and per day, since 1 January 2026 | 2026 finance law, article 20 |
| Age of a car when it joins a fleet (3 months under 7 fiscal horsepower, 12 months otherwise) and when it must leave it | [Rental specifications of 16 January 2020](https://www.transport.tn/uploads/CahierCharges/81.pdf) |
| Operating card, technical inspection, insurance and road tax valid until the return | Same text |

Have an accountant and a lawyer check the amounts and the contract terms before a real use. The signature drawn on the screen is not a certified electronic signature, and the contract says so.

## Run it on your machine
You need Docker.

```bash
cp .env.example .env              # choose your own passwords, the file explains each line
docker compose up --build --wait  # the first start takes a few minutes
```

- The application: http://localhost:8090
- Every e-mail it sends: http://localhost:8025 (nothing leaves your machine)

With a `DEMO_PASSWORD`, the first start writes one year of synthetic data for three agencies. Sign in with that password as `admin@jasmin.example` (administrator), `equipe@jasmin.example` (employee) or `lina@example.test` (customer). Without it, you start with an empty application: click "Open my agency".

`docker compose down` stops everything and keeps the data.

## Put it online
You need a server with Docker, a domain name that points to it, and any mail service that speaks SMTP. In `.env`, fill in the last part: `COMPOSE_FILE`, `DOMAIN`, `SMTP_HOST`, `SMTP_USER`, `SMTP_PASSWORD`, `EMAIL_FROM`. Leave `DEMO_PASSWORD` empty. The same command then also gives you:

- HTTPS with an automatic certificate (Caddy), and no other open port
- real e-mails
- a backup every night, kept 14 days in `backups/`; copy that folder to another machine

To put a backup back:

```bash
docker compose stop api
docker compose exec backup bash /restore.sh fleetly-2027-01-31.dump
docker compose start api
```

The backup is read into a new database first, and the current one is set aside, never erased.

**WhatsApp (optional).** Without it, employees send the prepared message in one click. For automatic sending, create a WhatsApp Business account, submit the texts of `deploy/whatsapp/templates.json` for approval, then fill in the two `WHATSAPP_` lines. Only customers who agreed receive them.

## Connect real GPS trackers
The simulator uses the same entry as a real device, so the map, the routes and the alerts do not change:

```http
POST /api/tracking/positions
X-Device-Key: <key of the agency>

{ "positions": [ { "vehicleId": "…", "at": "2027-01-15T09:30:00Z", "longitude": 10.18, "latitude": 36.81, "speedKmh": 54, "heading": 90 } ] }
```

Car trackers speak many protocols. A gateway such as [Traccar](https://www.traccar.org) reads most of them and can forward each position over HTTP; a small adapter then translates its device number into a Fleetly car. That adapter, and the page where an agency creates its key, are the next step: today only the demonstration agencies have keys.

## Tests and measures

| What | Result |
|---|---|
| Rules (prices, periods, payments, contracts, service plans) | 59 tests |
| API with a real PostgreSQL: isolation, races, money, messages, documents | 184 tests |
| Interface | 46 tests |
| Browser journeys on the whole application in Docker | 23 on a desktop screen, 22 on a phone; accessibility checked with axe on the pages visited |
| 10 customers asking for the same car at the same moment, 50 rounds | one winner every time |
| Known vulnerabilities in the libraries | none (`npm audit`, `dotnet package list --vulnerable`) |

Response times on one laptop (i5-13450HX, 16 GB), through the web server of the Docker stack, one year of data for three agencies, 60 % visitors and 40 % agency pages, request limits raised for the measure. k6 runs on the same machine, so there is no network time: these are not production figures.

| Traffic | Median | 95 % | 99 % | Errors |
|---|---|---|---|---|
| 200 reads per second, 3 runs of 15 s | 3.2 to 3.9 ms | 15 to 18 ms | 18 to 29 ms | 0 of 9,003 |
| The same with 580 GPS positions written per second, 1 run of 15 s | 3.0 ms (reads), 5.7 ms (writes) | 15 ms, 7 ms | 17 ms, 9 ms | 0 of 3,302 |

## Development
You need the .NET 10 SDK, Node 24 and Docker (the API tests start their own PostgreSQL).

```bash
dotnet test                       # rules, then the API against a real PostgreSQL
cd web && npm ci && npm test      # interface
npm start                         # interface with live reload, http://localhost:4200, on the API of the Docker application
```

| Folder | Content |
|---|---|
| `api/src/Fleetly.Domain` | The rules: prices, periods, payments, contracts, service plans. No database, no web |
| `api/src/Fleetly.Infrastructure` | Tables, SQL migrations, PDF documents |
| `api/src/Fleetly.Api` | One folder per subject: accounts, storefront, office, payments, rental, messages, tracking |
| `api/src/Fleetly.Migrator` | Applies the migrations and writes the demonstration data |
| `api/src/Fleetly.GpsSimulator` | Drives the cars of the demonstration |
| `web` | Angular application and its browser journeys (`e2e`) |
| `deploy` | HTTPS, web server, backups, WhatsApp texts |
| `guide` | The illustrated guide |

GitHub Actions checks the format, the build, the tests, the known vulnerabilities and the whole application in Docker with a browser.

## Credits
Photos of the cars: Wikimedia Commons, with their authors and licences on the "Photo credits" page of the application. Map: [OpenFreeMap](https://openfreemap.org), © OpenMapTiles, data from OpenStreetMap. Fonts: Anybody and Instrument Sans (SIL Open Font License). PDF documents: QuestPDF, Community licence.

The code is under the MIT licence. The photos of the cars keep their own licences.
