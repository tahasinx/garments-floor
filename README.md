# Garments Floor

Runs the production floor of a garments factory: cutting, sewing lines, quality, finishing and piece-rate pay. One scan of a bundle ticket feeds all of it. In English and Bangla.

![The sewing floor, live](docs/floor.png)

![The dashboard](docs/dashboard.png)

![The floor in Bangla, dark theme](docs/floor-bangla.png)

## What it does

- **Cutting.** Splits an order into lays that cut exactly the ordered sizes, then prints a QR ticket for every bundle. A bundle never mixes two fabric rolls, because shades differ.
- **Sewing.** Shows each line's output against its target, where pieces pile up, and which step is slowest. Stops are timed and given a reason.
- **Quality.** A fault is traced to whoever sewed it from the scans. Final inspection follows ISO 2859-1 (AQL 2.5 major, 4.0 minor).
- **Line balancing.** Seats any number of operators so that the slowest step is as fast as possible.
- **Pay.** Adds up good pieces by operator and rate, and tops up to the guaranteed wage.
- **Shipping.** Predicts the day an order is packed from recent output and warns when it will be late.

## Run it

You need the .NET 10 SDK, and Node 22 to build the web app.

```sh
cd web
npm install
npm run build
cd ..
dotnet run --project src/GarmentsFloor.Api --urls http://localhost:5080
```

Open http://localhost:5080, choose **Open the demo** and pick a role. The factory, its people and its buyers are invented. The demo clock starts at 14:20 and runs six times faster than real time until the shift ends.

## How it is built

| Folder | What is in it |
|---|---|
| `src/GarmentsFloor.Domain` | The factory's rules in plain C#, with no packages |
| `src/GarmentsFloor.Api` | ASP.NET Core API, roles, and SignalR live updates |
| `web` | React and TypeScript |

- A step can never report more pieces than the step before passed on, so work cannot be scanned, or paid, twice.
- Money is counted in whole paisa and rounded once, in the worker's favour.
- The API answers with codes, not sentences. The browser turns them into English or Bangla.
- Live messages only say that something changed. Screens ask the API again, so nobody receives data their role may not read.

## Not done yet

Data is kept in memory and is lost on restart. SQL Server with EF Core is the next step, and `FloorStore` is the class it replaces. `TemporaryRunner.cs` stands in for xUnit until that package is added.

## Tests

```sh
dotnet run --project tests/GarmentsFloor.Domain.Tests
dotnet run --project tests/GarmentsFloor.Api.Tests
cd web
npm test
npx playwright install chromium
npm run e2e
```
