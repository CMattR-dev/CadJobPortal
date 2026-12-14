# CAD Job Portal

![CI](https://github.com/CMattR-dev/CadJobPortal/actions/workflows/ci.yml/badge.svg)

An ASP.NET Core web app for submitting CAD automation jobs, getting them approved, and running them.

Engineers upload a parameter file (CSV, DXF, IPT and so on) in the browser. A designated approver reviews it from a personal link, previews STL files in 3D, and approves or rejects it. Approved jobs go to the CAD engine that handles that file type. Every step is written to an audit trail.

This is the web and workflow layer of **Restack Studio**, a CAD automation product I'm building. The real Inventor, AutoCAD and Fusion engines are in a private repo. In this repo, simulated engines implement the same `IAutomationEngine` interface, so the whole workflow runs without any CAD software installed.

> Demo video of the full version driving Inventor: _link coming_

## How it fits together

```
Browser (index.html) ──upload──> AutomationController ──> ServerJobManager (bounded in-memory queue)
                                                                  │
Approver (approve.html) ──token──> ApproverController ──approve──┘
                                                                  │
                                    JobRunnerWorker <── approved ─┘
                                          │
                                   MultiCadDispatcher ──> ModuleService ──> IAutomationEngine
                                                                            (Inventor / AutoCAD / Fusion)
SQLite (EF Core): approvers, users, roles      Audit trail: monthly JSONL files + optional Teams/Slack webhook
```

## Run it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
git clone https://github.com/CMattR-dev/CadJobPortal.git
cd CadJobPortal
dotnet run --project src/CadJobPortal
```

Open http://localhost:8000. In development mode the console prints two things:

- **Demo approver link:** open it to get the approval page.
- **Admin key:** needed for the admin endpoints below. They also only accept requests from the same machine.

Then:

1. Upload `samples/plates.csv` from the portal.
2. Open the approver link. The job is waiting there. Approve it.
3. Within a few seconds the job runner picks it up, the simulated Inventor engine "builds" the parts, and the job shows as Completed. The result report is in `src/CadJobPortal/App_Data/jobs/<job id>/`.

To see a failed run, upload a file with `fail` in its name.

## Tests

```
dotnet test CadJobPortal.slnx
```

- **Unit tests:** job queue rules, file name sanitizing, engine routing, approver tokens (against in-memory SQLite) and the job runner.
- **Integration tests:** the whole app is hosted in memory with `WebApplicationFactory` to test upload, authorization and the approval flow over HTTP.

GitHub Actions runs the build and tests on every push.

## API

| Endpoint | Who | What |
|---|---|---|
| `POST /api/automation/run-automation` | Anyone on the network (rate limited) | Upload a job file |
| `GET /api/approver/me`, `GET /api/approver/jobs` | Approver link | Who am I, pending and recent jobs |
| `GET /api/approver/jobs/{id}/file` | Approver link | Download or preview the uploaded file |
| `POST /api/approver/jobs/{id}/approve` or `/reject` | Approver link | Decide a job, with an optional note |
| `GET /api/automation/manager/jobs` | Admin | All jobs |
| `POST /api/automation/manager/approve/{id}`, `/reject/{id}` | Admin | Decide directly |
| `POST /api/automation/manager/run-result/{id}?success=` | Admin | Report a run from an external runner |
| `POST /api/automation/manager/clear-queue` | Admin | Clear the queue |
| `GET/POST /api/admin/approvers`, `DELETE /api/admin/approvers/{id}` | Admin | List, assign or revoke approvers |

## Design decisions

- **Approver links instead of passwords.** Each approver gets a random 256-bit token. Only its SHA-256 hash is stored, so a copy of the database can't approve anything. The token sits after the `#` in the link, which browsers never send to the server or write to logs. Assigning someone new to a slot instantly kills the old link.
- **Admin actions are locked to the host machine.** They need a per-run random key, compared in constant time, and a loopback address. In the full product the desktop app holds that key.
- **Bounded queue.** It caps waiting jobs and total bytes held in memory, frees file bytes as soon as a job finishes, and keeps only recent history. A job can only be decided once, even with two approvers acting at the same moment.
- **Safe uploads.** File names are stripped of paths and illegal characters, the file type has to map to a known engine, size is capped and uploads are rate limited per client.
- **Schema versioning without EF migrations.** A small migrator stamps SQLite's `user_version` and applies ordered upgrade scripts. That suits a desktop-installed database that customers upgrade in place.
- **Pluggable engines.** Routing lives in one place (`ModuleService`). Adding a CAD platform means one new `IAutomationEngine` class.

## Configuration (`appsettings.json`)

| Setting | Default | Notes |
|---|---|---|
| `Urls` | `http://localhost:8000` | Where the portal listens |
| `Storage:DataRoot` | `App_Data` | Database, audit files, job workspaces |
| `Server:PublicBaseUrl` | (empty) | Base address used in approver links |
| `Notifications:WebhookUrl` | (empty) | Teams/Slack incoming webhook (HTTPS only) |
| `JobRunner:Enabled` | `true` | Turn off to run jobs from an external runner |
| `Engines:SimulatedRunMs` | `1500` | How long a simulated CAD run takes |

## Tech

C# / .NET 10, ASP.NET Core Web API, EF Core with SQLite, background services, rate limiting, xUnit, `WebApplicationFactory`, GitHub Actions, plain JavaScript and Three.js for the browser side.
