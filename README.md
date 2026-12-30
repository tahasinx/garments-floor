# Garments Floor

[![CI](https://github.com/tahasinx/garments-floor/actions/workflows/ci.yml/badge.svg)](https://github.com/tahasinx/garments-floor/actions/workflows/ci.yml)

Runs the production floor of a garments factory: cutting, sewing lines, quality, planning, machines and piece-rate pay. One scan of a bundle ticket feeds all of it. In English and Bangla.

Built with .NET 10, ASP.NET Core, EF Core, SQL Server, SignalR, React and TypeScript.

![The sewing floor, live](docs/floor.png)

## Try it

With Docker:

```sh
docker compose up --build
```

Open http://localhost:8080, choose **Open the demo** and pick a role. The factory, its people and its buyers are invented. The demo clock starts at 14:20 and runs six times faster than real time until the shift ends.

For an empty factory that keeps its data, put `DEMO=false` in a file named `.env` next to `docker-compose.yml` first. The first visitor sets the factory up and becomes its manager.

Without Docker you need the .NET 10 SDK and Node 22. This runs the same demo in memory:

```sh
cd web
npm install
npm run build
cd ..
dotnet run --project src/GarmentsFloor.Api --urls http://localhost:5080
```

## What it does

- **Cutting.** Splits an order into lays that cut exactly the ordered sizes, and prints a QR ticket for every bundle. A bundle never mixes two fabric rolls, because shades differ.
- **Sewing.** Shows each line's output against its target, where pieces pile up, and which step is slowest. Stops are timed and given a reason, down to the machine.
- **Scanning without a network.** Phones keep scanning when the Wi-Fi drops and send later. No scan is lost or counted twice, and one that breaks a rule comes back with the reason.
- **Line planning.** Drag an order to a line and see which ship dates move. New styles are planned with a slow start, learned from how fast that line picked up its last style.
- **Better seating.** Compares each person's real speed and the machines they know, and suggests the few moves that lift the slowest step.
- **Alerts.** Stopped lines, missed targets, piles, faults, late orders and machines due for service. An alert nobody takes on goes up to the manager.
- **Machines.** Service by date, or at once when a machine keeps breaking down.
- **Quality.** A fault is traced from the scans to whoever sewed it. Final inspection follows ISO 2859-1.
- **Pay.** Adds up good pieces by operator and rate, and tops up to the guaranteed wage.
- **Buyer portal.** Buyers follow their own orders and inspection reports, and see nothing else.
- **Activity.** Every change, and who made it.

![Dragging orders between lines](docs/planning.png)
![The learning curve and suggested seats of one line](docs/line.png)
![The floor in Bangla, dark theme](docs/floor-bangla.png)

## How it is built

| Folder | What is in it |
|---|---|
| `src/GarmentsFloor.Domain` | The factory's rules in plain C#, with no packages |
| `src/GarmentsFloor.Api` | The API, roles, live updates and background checks |
| `src/GarmentsFloor.SqlServer` | EF Core model, migrations and storage |
| `src/GarmentsFloor.Host` | The API on SQL Server, which is what Docker runs |
| `web` | React and TypeScript, installable on a phone |

Decisions worth knowing about:

- **Reads come from memory, changes go to SQL Server first.** The app loads the factory once and answers from memory. A change is kept only after its transaction is saved. If saving fails, memory is thrown away and read again.
- **One server writes to a database.** A lock held in SQL Server turns a second one away. That is the price of the point above. It suits one factory, not a chain of them.
- **The database has the last word.** Unique scan ids, one open stop per line, checks on quantities, and a trigger that refuses any edit to the activity list.
- **A step can never report more pieces than the step before passed on**, so work cannot be scanned, or paid, twice. The phone applies the same rule offline.
- **Offline scans carry their age, not a time**, so a phone with a wrong clock does no harm.
- **Buyers get their own endpoints and types.** Somebody else's order answers exactly like one that does not exist.
- **Money is counted in whole paisa** and rounded once, in the worker's favour.
- **The API answers with codes, not sentences.** The browser turns them into English or Bangla. A test fails if any code has no translation.

## Settings

| Variable | Meaning |
|---|---|
| `ConnectionStrings__Floor` | SQL Server connection string |
| `Demo__On` | `true` starts the invented factory afresh at every start and **deletes what the database held** |
| `Keys__Folder` | Where sign-in keys are kept, so that a restart signs nobody out |

Put the app behind HTTPS for real use. Phones only allow the camera and offline scanning on a secure address or on `localhost`.

## Tests

```sh
dotnet test tests/GarmentsFloor.Domain.Tests
dotnet test tests/GarmentsFloor.Api.Tests
docker compose up --detach database
dotnet test tests/GarmentsFloor.SqlServer.Tests
cd web
npm test
npx playwright install chromium
npm run e2e
```

Every API test runs twice, once in memory and once on a real SQL Server. The browser tests cut the network, scan, reload and reconnect.

## Licence

Copyright 2026 Tahasin Islam. All rights reserved. You may read this code and run it to evaluate it. Any other use needs written permission. See [LICENSE](LICENSE).
