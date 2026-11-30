---
id: FIDES-ENFORCEMENT-POINT-INVENTORY
title: Enforcement-point inventory for the applications that use Fides
status: draft
version: 0.1.0
created: 2026-11-30
updated: 2026-11-30
owners:
  - fides
related_documents:
  - docs/architecture/AUTHORIZATION-OWNERSHIP.md
  - docs/architecture/SECURITY-ARCHITECTURE.md
  - docs/requirements/FIDES-REQUIREMENTS.md
  - research/decisions/DF-FIDES-2026-0010--authorization-ownership.md
  - research/decisions/DF-FIDES-2026-0016--shared-echelon-github-app-until-external-users.md
tags: [authorization, enforcement, inventory, applications]
provenance:
  contributions:
    EXE-20261130T213639261Z-b53bfbe9:
      operations: [created]
      at: 2026-11-30T21:45:49.802Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Authorization ownership and data authority review (WI-0032)"
---

# Enforcement-point inventory

Where each protected operation of each application that signs in through
Fides is actually enforced, and whether the person it is enforced against
can bypass it. It answers FID-AUZ-002 ("every protected operation MUST be
enforced at a point the requesting user cannot bypass") for the three
applications that exist, and states plainly where the answer is no.

**This is Fides's cross-check, not the applications' own lists.**
FID-AUZ-002's acceptance asks each application to list its protected
operations and review the list before production. Nothing here replaces
that; it records what Fides found reading their source, so the gap is known
before any application is reviewed. FID-AUZ-002 stays `missing`.

## 1. Method and limits

- **Read-only inspection of source** on 2026-11-30: Chrona at `c0bd2df`,
  Summa at `e93993f`, Signal at `ffb69fc` (siblings checked out beside this
  repository). Nothing was run, deployed or tried against GitHub.
- A capability is read from each application's `Access` module and its
  call sites; a data boundary from its deployment-configuration documents
  and its storage code. A claim here is only as current as those commits.
- **Not checked:** how each application is hosted (response headers, who
  can change the deployed bundle), the consuming applications' tests, and
  anything about real GitHub (FID-TEST-006, WI-0063).

### Classification

The ownership document's three classes (AUTHORIZATION-OWNERSHIP.md
section 3):

| Class | Meaning |
|---|---|
| repository-enforced | GitHub refuses it for a person without the repository permission, whatever the browser does |
| server-enforced | A server-side point the person cannot reach around refuses it |
| advisory | Only code the person's own browser runs refuses it; a person with the repository permission can do it by calling GitHub directly (SEC-THR-109) |

## 2. What is true of all three

1. **Each is a browser application with Arca storage on GitHub.** The
   decision code is F# compiled to WebAssembly and runs in the person's
   browser, with the person's own GitHub App user token. There is no
   server-side enforcement point, so **no operation is server-enforced**
   (FID-AUZ-004, DF-FIDES-2026-0010).
2. **The roster is stored with the data.** Membership and capabilities are
   records in the application's data repository (Chrona
   `records/chrona.member/<principal>.json`; Summa and Signal likewise, as
   member and administrator records), readable and writable by anyone with
   write access to that repository. A person with write access can rewrite
   their own membership. That is the self-elevation FID-AUZ-006 and
   FID-AUZ-007 exist to prevent, and the administrators-only repository
   they require does not exist in any of the three. Until it does, **every
   capability finer than the repository is advisory**.
3. **The bootstrap administrators come from deployment configuration**, by
   GitHub numeric account id, not from the data (Chrona, Summa and Signal
   each document this). The configuration is served with the application,
   so its integrity is the hosting's, not GitHub's.
4. **What GitHub does enforce** is reach to the repository: a token reaches
   it only when the App is installed on it, the App's permissions allow the
   call and the person can access the repository (DF-FIDES-2026-0016,
   FID-DATA-002). Read access reads everything in the repository; write
   access writes anything in it.
5. **One repository per permission boundary** is how an application turns an
   advisory distinction into an enforced one (ARCA-LOC-004). Chrona and
   Summa document it as the way to separate their data from each other's
   and between organizations (CHX-DATALOC-004, CHX-025, SUM-DATALOC-004);
   it is a deployment choice, not something the code enforces.
6. **Every application passes the Fides principal into the commit.**
   Chrona (`StoreState.fs`), Summa (`Commands.fs`) and Signal
   (`AdminWork.fs`) build the Arca actor id from the `github:<subject>`
   principal, so commits are attributable (FID-DATA-007). Signal's
   automated import acts as `signal/import`.
7. **All three share one GitHub App per environment today**
   (DF-FIDES-2026-0016), so a token from any of them reaches every data
   repository the person can reach, until FID-DATA-009 (WI-0043).

## 3. Chrona

Decision code: `Chrona.Domain.Access.authorize`. Callers:
`Chrona.Engine/App/Update/UpdateEvents.fs` (`requirement` and
`authorized`, which gate each command before it runs),
`UpdateResolving.fs`, `UpdatePeriods.fs`, `Chrona.Application/Store/StorePublications.fs`
(publishing), `StoreElsewhere.fs` and `Persistence.fs`. The engine also
projects `permits` into the view so controls are hidden; that is
presentation, not enforcement (FID-AUZ-002).

| Operation group | Capabilities | Decision point | Enforcement point | Class |
|---|---|---|---|---|
| Record, amend, submit own time; attest own day | `RecordOwnTime`, `AmendOwnTime`, `SubmitOwnTime`, `AttestOwnDay` | `Access.authorize` in `UpdateEvents.authorized`; `Persistence.fs` for amendment | GitHub write access to the data repository, for any record | advisory |
| View own time | `ViewOwnTime` | engine projection (`Project.fs`) | GitHub read access to the repository | advisory |
| View the organization's time | `ViewOrganizationTime` | `UpdateReports.fs`, `StoreElsewhere.fs` | GitHub read access reads every member's records | advisory |
| Approve, reject, reopen time | `ApproveTime`, `RejectTime`, `ReopenTime` | `UpdatePeriods.fs`, `UpdateEvents.authorized` | GitHub write access | advisory |
| Manage projects, activity types, tags | `ManageProjects`, `ManageActivityTypes`, `ManageTags` | `UpdateEvents.authorized` | GitHub write access | advisory |
| Manage the roster and settings; rebuild the index | `ManageOrganizationSettings` | `Access.executeAll` in `UpdateMembers.fs`; `authorized` | GitHub write access; the roster is in the same repository | advisory |
| Export time | `ExportTime` | `UpdateEvents.authorized` | GitHub read access | advisory |
| Publish billable time to Summa | `PublishBillableTime` | `StorePublications.fs` (`Access.authorize`) | GitHub write access to Chrona's repository and to Summa's | advisory |
| Keep organizations apart | membership of one roster | `Access.authorize` (`OrganizationMismatch`) | One repository per organization when configured (CHX-025) | repository-enforced when each organization has its own repository; advisory when they share one |

## 4. Summa

Decision code: `Summa.Access.Access.decide` (authorization, then the
approval gate), called from `Summa.Storage/Commands.fs` for every domain
command (`request.Capability`) after the roster is re-read from the stored
member records; also `Migrations.fs` and, for founding an organization,
`Summa.Storage/Governance.decide` (configuration-listed administrators
only).

| Operation group | Capabilities | Decision point | Enforcement point | Class |
|---|---|---|---|---|
| View the books | `ViewFinancials` | route capability lists (`Summa.Web.Engine/Routes.fs`) and the engine's projection; a Limen route guard, which is not authorization | GitHub read access reads every record | advisory |
| Draft and propose invoices | `CreateDraftInvoice`, `ProposeInvoice`, `ImportSourceTime`, `RecordExpense` | `Commands.decide` | GitHub write access | advisory |
| Issue, void, number invoices; credit memos; refunds; write-offs | `IssueInvoice`, `VoidInvoice`, `OverrideInvoiceNumber`, `CreateCreditMemo`, `ApplyCreditMemo`, `RefundCustomer`, `WriteOffReceivable` | `Commands.decide`; approval gate (`defaultApprovalGates`) | GitHub write access; the gate that makes an agent's request wait for a person runs in the same browser | advisory |
| Payments | `RecordPayment`, `AllocatePayment`, `ReversePayment` | `Commands.decide` | GitHub write access | advisory |
| Journal, adjustments, periods | `PostJournalEntry`, `ReverseJournalEntry`, `PostManualAdjustment`, `ClosePeriod`, `ReopenPeriod` | `Commands.decide` | GitHub write access; a closed period is a rule in the code, not a repository setting | advisory |
| Billing terms and rates | `ManageBilling`, `OverrideRate`, `DeliverInvoice` | `Commands.decide` | GitHub write access | advisory |
| Export | `ExportData` | `Accounting.fs` (`mayExportOn`), the engine's projection | GitHub read access | advisory |
| Organization, users, settings | `ManageOrganization`, `ManageUsers`, `ManageSettings` | `Commands.decide`; `Governance.decide` | GitHub write access; the roster is in the same repository | advisory |
| Separation from Chrona and other applications | n/a | n/a | A repository of Summa's own (SUM-DATALOC-004) | repository-enforced when so deployed |

Summa's approval gate is the strongest control among the three and still
advisory: it separates what an agent may do from what a person may do inside
the code, not at GitHub.

## 5. Signal

Decision code: `Echelon.Signal.Admin.Access.authorize`, called from
`GroupStore.fs`, `GroupAdmin.fs` and `GovernanceStore.fs`; the interface
also withholds capabilities by credential state through
`Credential.usable` (read-only credential, offline, unverifiable provider).
Signal's own `SECURITY-REVIEW.md` says the same: no server, GitHub's
repository permissions are the enforcement point, and the capability model
gates the UI and commands.

| Operation group | Capabilities | Decision point | Enforcement point | Class |
|---|---|---|---|---|
| Read results | `ViewResults` | not traced to a call site in this inspection | GitHub read access | advisory |
| Import and manage groups | `ImportSubmissions`, `ManageGroups` | `GroupStore.fs`, `GroupAdmin.fs` (`permitted`) | GitHub write access | advisory |
| Author, review, publish templates | `EditDrafts`, `ReviewTemplates`, `PublishTemplates` | `TemplateStore.fs` (`permitted`) | GitHub write access; review separate from publication is code-enforced only | advisory |
| Reports, export | `BuildReports`, `ExportData` | `ConfigStore.fs`, `ReportStore.fs` (`permitted`) | GitHub read or write access | advisory |
| Seal a dataset or finalize a group | `SealAndFinalize` | `GroupAdmin.fs` | GitHub write access; sealing is a record the browser writes | advisory |
| Roster changes | `ManageAdministrators` | `Access.authorize` (`Access.fs:235`) | GitHub write access; the roster is in the same repository | advisory |
| Storage settings, migration, repair, lifecycle | `ManageStorage` | `GovernanceStore.fs` | GitHub write access | advisory |
| Write at all | credential's write grant | `Credential.usable` | GitHub: a read-only token cannot write | repository-enforced |

The last row is the one operation in the inventory a person cannot reach
around: a token GitHub treats as read-only cannot write, whatever the
browser does.

## 6. Findings

| ID | Finding | Requirement | Next step |
|---|---|---|---|
| EP-1 | No operation finer than a repository is enforced anywhere the person cannot bypass. All three are `advisory` for every capability. | FID-AUZ-002, FID-AUZ-004 | The applications record this in their own lists; a server-side point or a repository split decides it per operation (WI-0068, WI-0036) |
| EP-2 | The roster is stored beside the data and is rewritable by any writer, so a role is only as strong as the repository's write list. | FID-AUZ-006, FID-AUZ-007 | Administrators-only repository and the negative test against GitHub (WI-0036, WI-0063) |
| EP-3 | An application's hidden controls (`canManageMembers`, `canSubmitPeriod`, `cannotReject` and similar in Chrona; the capability-gated views in Summa and Signal) are presentation. None of them may be cited as authorization. | FID-AUZ-002 | Each application's own list names the decision point, not the control |
| EP-4 | One shared GitHub App serves all three, so a token from one reaches the others' repositories. | FID-DATA-009, SEC-THR-107 | WI-0043 |
| EP-5 | Bootstrap administrators come from configuration served with the application. | FID-AUZ-006 | Hosting integrity (FID-OPS-009, FID-UX-014) |

Review this inventory when an application adds a capability, adds a server
side, splits its repositories, or moves to its own GitHub App; and before
any person other than the owner signs in to any of them.
