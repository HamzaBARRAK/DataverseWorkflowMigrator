# Guide: creating the reference workflows (WMREF)

> **Update of 2026-12-20**: `tools/DwmLab setup` creates 12 of these workflows automatically (in the shape produced by the designer, validated by Dataverse) and `DwmLab scan` reads the XAML read-only into `corpus/.local/scan/` (never versioned). The **Assign** (WMREF-05) and **Send e-mail from a template** (WMREF-10) steps were created by hand in the designer, as described here: the online validation refuses these activities when they are written by a tool.

This guide describes the 23 classic workflows of the reference corpus, to be created by hand in a development environment (Power Apps Developer Plan). They cover every step of the mapping table of the specification. They are then exported by the corpus export tool to `corpus/reference/`.

**Absolute rule**: development environment only, no customer data.

> This guide has not yet been run end to end on a real environment. The labels of the classic designer (in English) are given from memory: if a label or an option differs, follow the intent described and record the difference in the "Differences found" section at the end of this document.

## 1. Preparing the environment

### 1.1 Environment

- Developer environment (Power Apps Developer Plan), with Dataverse.
- Base language: **English** recommended, so that the labels stored in the XAML are consistent across the corpus.
- The Dynamics 365 applications are not required: only the `account`, `contact`, `task`, `phonecall` and `email` tables and one custom table are used.

### 1.2 Publisher and solution

1. In make.powerapps.com, create a publisher **WMRef**, prefix **`wmref`**.
2. Create an unmanaged solution **WMReference** (publisher WMRef). Everything below is created in this solution.

### 1.3 Custom table `wmref_projet` (for WMREF-21 and 22)

| Item | Value |
| --- | --- |
| Display name | Projet / Projets |
| Logical name | `wmref_projet` (expected entity set: `wmref_projets`, to be checked) |
| Ownership | User or team |
| Option | **Enable activities** ("Enable attachments / activities" depending on the interface): required so that a Task can be regarding it |
| Primary column | `wmref_name` (text) |
| Text column | `wmref_reference`, "Reference", text, 100 characters |
| Choice column | `wmref_phase`, "Phase", local choice: Initiation (100000000), Delivery (100000001), Closed (100000002) |
| Lookup | "Account" to `account`, **schema name `wmref_AccountId`** (capital letters on purpose: the OData navigation property name then differs from the logical name, which is what we want to test) |

Publish the customisations.

### 1.4 Team and e-mail template

- **Team**: "WMRef Team", root business unit, type Owner (for WMREF-05).
- **E-mail template**: type **Account**, title "WMRef Account welcome", subject `Welcome {Account Name}`, two-line body containing `{Account Name}` and `{Account Number}` (for WMREF-10).

### 1.5 Custom activity `WMRef.Activities` (for WMREF-19)

1. Build: `dotnet build samples/WMRef.Activities -c Release`. The file to register is `samples/WMRef.Activities/bin/Release/net462/WMRef.Activities.dll` (signed with a sample public key).
2. Plugin Registration Tool → *Register New Assembly* → choose the DLL → isolation **Sandbox**, storage **Database**.
3. On the type `WMRef.Activities.CalculateDiscount`: **FriendlyName** "Calculate Discount", **WorkflowActivityGroupName** "WMRef".
4. Add the assembly to the WMReference solution.

Inputs: Revenue (Money, required), Employees (Whole number), Account (Account lookup). Outputs: Discount rate (Decimal), Summary (text).

## 2. Conventions for all workflows

- **Creation**: WMReference solution → *New* → *Automation* → *Process* → **Workflow** (Workflow category). For a real-time workflow, **clear** "Run this workflow in the background".
- **Name**: exactly the one in the table (prefix `WMREF-NN`), in English.
- **Workflow description**: one sentence repeating the "Covers" column.
- **Description of each step** (text box next to the step): **`S1`, `S2`, …** in display order, with the branch number for conditions (`S3`, `S3.1`, `S3.2`…). These markers let the tests link each element of the XAML to this guide.
- **Dynamic values**: with the *Form Assistant* ("Dynamic Values"), using the operator indicated (Set to, Append with, Increment by, Multiply by, Clear).
- **Activation**: all workflows are **activated**, except **WMREF-20** (left as a draft).
- Abbreviations below: **BG** = background, **RT** = real-time, **Org** = Organization, **BU** = Business Unit, **P:C BU** = Parent: Child Business Units.

## 3. Overview

| # | Name | Table | Mode | Trigger | Scope | Covers |
| --- | --- | --- | --- | --- | --- | --- |
| 01 | WMREF-01 Account create - follow-up task | account | BG | Create | Org | Create record, dynamic value, date + 7 days |
| 02 | WMREF-02 Account phone change - update self | account | BG | Update (telephone1, fax) | User | Update of the current record, operators |
| 03 | WMREF-03 Contact create - update parent account | contact | BG | Create | Org | Update of a related record (polymorphic customer lookup) |
| 04 | WMREF-04 Contact - task from related values | contact | BG | Create + Update (parentcustomerid) | BU | Two distinct relationships, default value |
| 05 | WMREF-05 Account create - assign | account | BG | Create | Org | Assign (fixed and dynamic) |
| 06 | WMREF-06 Account credit hold - deactivate | account | BG | Update (creditonhold) | Org | Change status |
| 07 | WMREF-07 Account - categorize (nested conditions) | account | BG | Create + Update (revenue, numberofemployees) | Org | If / Otherwise if / Otherwise, AND / OR, nesting |
| 08 | WMREF-08 Task due date - priority | task | BG | Update (scheduledend) | User | Conditions on (relative) dates |
| 09 | WMREF-09 Contact create - welcome email | contact | BG | Create | Org | Typed e-mail |
| 10 | WMREF-10 Account create - template email | account | BG | Create | Org | E-mail from a template |
| 11 | WMREF-11 Task create - timed waits | task | BG | Create | Org | Wait for a duration, wait until a date |
| 12 | WMREF-12 Task - wait until completed | task | BG | Create | Org | Wait condition, parallel wait branch |
| 13a | WMREF-13a Account child - owner review task | account | BG | Child only | Org | Child workflow (subprocess) |
| 13b | WMREF-13b Account owner change - start child | account | BG | Update (ownerid) | Org | Start a child workflow |
| 14 | WMREF-14 Account name - stop workflow | account | BG | Update (name) | Org | Stop: canceled and succeeded |
| 15 | WMREF-15 Account real-time pre - validate and categorize | account | RT, Before | Update (revenue, numberofemployees) | Org | Real-time Pre, blocking with a message |
| 16 | WMREF-16 Contact real-time post - job title | contact | RT, After | Update (jobtitle) | Org | Real-time Post, run as the calling user |
| 17 | WMREF-17 Account delete - trace task | account | BG | Delete | Org | Delete trigger |
| 18 | WMREF-18 Contact on demand - verify | contact | BG | On demand + Create | P:C BU | On demand, scope 3 |
| 19 | WMREF-19 Account revenue - custom discount | account | BG | Update (revenue) | Org | Custom workflow activity |
| 20 | WMREF-20 Account onboarding (complex, draft) | account | BG | Create + Update (revenue, primarycontactid) | Org | High score, deactivated workflow |
| 21 | WMREF-21 Projet create - update account and task | wmref_projet | BG | Create | Org | Custom table, entity set, mixed-case lookup |
| 22 | WMREF-22 Account create - create projet | account | BG | Create | Org | Creation of a custom table record |

The scopes User (1), BU (2), P:C BU (3) and Org (4) are all represented; so are the modes BG, RT Before and RT After, and the Create, Update (with columns), Delete, On demand and Child triggers.

## 4. Workflow details

### WMREF-01 Account create - follow-up task

- **Properties**: Account · BG · Start when: *Record is created* · Scope: Organization.
- **S1** *Create Record* → **Task**:
  - Subject = `Follow up: ` + {Account Name (Account)}
  - Regarding = {Account (Account)}
  - Due = {Execution Time (Process)} **+ 7 days** (Form Assistant, Due field: date operator "7 Days After" Execution Time)
  - Priority = Normal

### WMREF-02 Account phone change - update self

- **Properties**: Account · BG · Start when: *Record fields change* → Main Phone (`telephone1`), Fax (`fax`) · Scope: **User**.
- **S1** *Update Record* → **Account** (the current record):
  - Description: operator **Append with** → `Phone changed to ` + {Main Phone (Account)}
  - Number of Employees: operator **Increment by** → `1`
  - Annual Revenue: operator **Multiply by** → `2`
  - Fax: operator **Clear**

### WMREF-03 Contact create - update parent account

- **Properties**: Contact · BG · Start when: *Record is created* · Scope: Organization.
- **S1** *Update Record* → in the list, choose **Company Name (Account)** (related record through `parentcustomerid`, polymorphic lookup):
  - Description = `New contact: ` + {Full Name (Contact)}

### WMREF-04 Contact - task from related values

- **Properties**: Contact · BG · Start when: *Record is created* and *Record fields change* → Company Name (`parentcustomerid`) · Scope: **Business Unit**.
- **S1** *Create Record* → **Task**:
  - Subject = {Account Name (Company Name (Account))} + ` / ` + {Full Name (Owner (User))}
  - Description = `Job title: ` + {Job Title (Contact)} with **Default value** `Unknown` ("Default value" box of the Form Assistant)
  - Regarding = {Contact (Contact)}

### WMREF-05 Account create - assign

- **Properties**: Account · BG · Start when: *Record is created* · Scope: Organization.
- **S1** *Check Condition*: Annual Revenue (Account) **is greater than** `1000000`
  - **S1.1** *Assign Record* → Account → **WMRef Team** (fixed value)
- **S2** *Default Action*
  - **S2.1** *Assign Record* → Account → {Owner (Parent Account (Account))} (dynamic value)

### WMREF-06 Account credit hold - deactivate

- **Properties**: Account · BG · Start when: *Record fields change* → Credit Hold (`creditonhold`) · Scope: Organization.
- **S1** *Check Condition*: Credit Hold (Account) **equals** `Yes`
  - **S1.1** *Change Status* → Account → **Inactive** (Inactive status)

### WMREF-07 Account - categorize (nested conditions)

- **Properties**: Account · BG · Start when: *Record is created* and *Record fields change* → Annual Revenue, Number of Employees · Scope: Organization.
- **S1** *Check Condition*: Annual Revenue **is greater than** `1000000` **AND** Address 1: Country/Region **equals** `France`
  - **S1.1** *Update Record* → Account: Category = **Preferred Customer**
- **S2** *Conditional Branch* ("Otherwise, if"): Annual Revenue **is greater than** `100000`
  - **S2.1** *Check Condition* (nested): Number of Employees **is greater than** `100` **OR** Main Phone **contains data**
    - **S2.1.1** *Update Record* → Account: Customer Size = Large *(if the column does not exist, set Description = `Mid revenue, large`)*
  - **S2.2** *Default Action* (of the nested condition)
    - **S2.2.1** *Update Record* → Account: Description = `Mid revenue, small`
- **S3** *Default Action*
  - **S3.1** *Update Record* → Account: Category = **Standard**

### WMREF-08 Task due date - priority

- **Properties**: Task · BG · Start when: *Record fields change* → Due (`scheduledend`) · Scope: **User**.
- **S1** *Check Condition*: Due (Task) **on or before** {Execution Time (Process)}
  - **S1.1** *Update Record* → Task: Priority = **High**
- **S2** *Check Condition*: Due (Task) with a **relative date operator** if the designer offers one (for example "Next X Days" = 3); otherwise, Due **on or after** {Execution Time (Process)}
  - **S2.1** *Update Record* → Task: Description = `Due soon`

### WMREF-09 Contact create - welcome email

- **Properties**: Contact · BG · Start when: *Record is created* · Scope: Organization.
- **S1** *Check Condition*: Email (Contact) **contains data**
  - **S1.1** *Send Email* → **Create New Message**:
    - From = {Owner (Contact)}; To = {Contact (Contact)}
    - Subject = `Welcome ` + {First Name (Contact)}
    - Body = `Hello ` + {First Name (Contact)} + `,` then a second, fixed line

### WMREF-10 Account create - template email

- **Properties**: Account · BG · Start when: *Record is created* · Scope: Organization.
- **S1** *Send Email* → **Use Template** → "WMRef Account welcome":
  - From = {Owner (Account)}; To = {Primary Contact (Account)}; Regarding = {Account (Account)}

### WMREF-11 Task create - timed waits

- **Properties**: Task · BG · Start when: *Record is created* · Scope: Organization.
- **S1** *Wait Condition*: **Process → Timeout** **For** **1 hour** (fixed duration)
- **S2** *Wait Condition*: **Process → Timeout** **Until** {Due (Task)} **+ 1 day** (relative date)
- **S3** *Update Record* → Task: Description = `Waits elapsed`

### WMREF-12 Task - wait until completed

- **Properties**: Task · BG · Start when: *Record is created* · Scope: Organization.
- **S1** *Wait Condition*: Activity Status (Task) **equals** `Completed`
  - **S1.1** *Update Record* → **Regarding (Account)**: Description = `Task completed: ` + {Subject (Task)}
- **S2** *Parallel Wait Branch*: **Process → Timeout** **For** **7 days**
  - **S2.1** *Create Record* → Task: Subject = `Reminder: ` + {Subject (Task)}, Regarding = {Regarding (Task)}

### WMREF-13a Account child - owner review task

- **Properties**: Account · BG · *Available to Run*: **As a child process** checked · **no** trigger checked in *Start when* · Scope: Organization.
- **S1** *Create Record* → Task: Subject = `Review new owner of ` + {Account Name (Account)}, Regarding = {Account (Account)}

### WMREF-13b Account owner change - start child

- **Properties**: Account · BG · Start when: *Record is assigned* (column `ownerid`) · Scope: Organization.
- **S1** *Start Child Workflow* → Account → **WMREF-13a Account child - owner review task**

> Activate WMREF-13a before WMREF-13b.

### WMREF-14 Account name - stop workflow

- **Properties**: Account · BG · Start when: *Record fields change* → Account Name (`name`) · Scope: Organization.
- **S1** *Check Condition*: Account Name **contains** `TEST`
  - **S1.1** *Stop Workflow* → **Canceled**
- **S2** *Default Action*
  - **S2.1** *Update Record* → Account: Description = `Name checked`
  - **S2.2** *Stop Workflow* → **Succeeded**

### WMREF-15 Account real-time pre - validate and categorize

- **Properties**: Account · **RT** (clear "background") · Start when: *Record fields change* → Annual Revenue, Number of Employees, **Before** · Execute as: **The owner of the workflow** · Scope: Organization.
- **S1** *Check Condition*: Number of Employees **is less than** `0`
  - **S1.1** *Stop Workflow* → **Canceled**, message (Set Properties): `The number of employees cannot be negative.`
- **S2** *Conditional Branch*: Annual Revenue **is greater than** `1000000`
  - **S2.1** *Update Record* → Account (current): Category = **Preferred Customer**

> In real time, *Record is created* normally offers only **After**: this is why this "Before" workflow is triggered on update. To be checked in the designer.

### WMREF-16 Contact real-time post - job title

- **Properties**: Contact · **RT** · Start when: *Record fields change* → Job Title (`jobtitle`), **After** · Execute as: **The user who made changes to the record** · Scope: Organization.
- **S1** *Create Record* → **Phone Call**: Subject = `Job title is now ` + {Job Title (Contact)}, Regarding = {Contact (Contact)}
- **S2** *Update Record* → **Company Name (Account)**: Description = `Contact job title updated`

### WMREF-17 Account delete - trace task

- **Properties**: Account · BG · Start when: *Record is deleted* · Scope: Organization.
- **S1** *Create Record* → Task: Subject = `Account deleted: ` + {Account Name (Account)} (no Regarding: the record no longer exists)

### WMREF-18 Contact on demand - verify

- **Properties**: Contact · BG · *Available to Run*: **As an on-demand process** checked · Start when: *Record is created* · Scope: **Parent: Child Business Units**.
- **S1** *Update Record* → Contact: Description = `Verified on ` + {Execution Time (Process)}

### WMREF-19 Account revenue - custom discount

- **Properties**: Account · BG · Start when: *Record fields change* → Annual Revenue · Scope: Organization.
- **S1** *Add Step* → **WMRef** → **Calculate Discount** (Set Properties):
  - Revenue = {Annual Revenue (Account)}; Employees = {Number of Employees (Account)}; Account = {Account (Account)}
- **S2** *Update Record* → Account: Description = {Summary (S1)} (Form Assistant → *Local Values* section → step S1)

### WMREF-20 Account onboarding (complex, draft)

A deliberately heavy workflow, to obtain a Complex or Redesign score. **Leave it as a draft (do not activate it).**

- **Properties**: Account · BG · Start when: *Record is created* and *Record fields change* → Annual Revenue, Primary Contact · Scope: Organization.
- **S1** *Create Record* → Task: Subject = `Onboard ` + {Account Name}, Due = Execution Time + 3 days
- **S2** *Check Condition*: Annual Revenue > `1000000` **AND** Primary Contact **contains data**
  - **S2.1** *Assign Record* → WMRef Team
  - **S2.2** *Send Email* (typed message) → To = {Primary Contact (Account)}, Subject = `Welcome ` + {Full Name (Primary Contact (Contact))}
  - **S2.3** *Check Condition* (nested): Number of Employees > `500`
    - **S2.3.1** *Update Record* → Account: Category = Preferred Customer
    - **S2.3.2** *Wait Condition*: Account Status (Account) **equals** `Inactive`, then **S2.3.3** *Update Record* → **Primary Contact (Contact)**: Description = `Account closed`
- **S3** *Default Action*
  - **S3.1** *Update Record* → Account: Category = Standard, Description = `Job title: ` + {Job Title (Primary Contact (Contact))} with Default value `n/a`

### WMREF-21 Projet create - update account and task

- **Properties**: **Projet** (`wmref_projet`) · BG · Start when: *Record is created* · Scope: Organization.
- **S1** *Check Condition*: Phase (Projet) **equals** `Delivery`
  - **S1.1** *Update Record* → **Account (Account)** (lookup `wmref_AccountId`): Description = `Project in delivery: ` + {Name (Projet)}
- **S2** *Create Record* → Task: Subject = `Kick-off ` + {Name (Projet)} + ` / ` + {Reference (Projet)}, Regarding = {Projet (Projet)}

### WMREF-22 Account create - create projet

- **Properties**: Account · BG · Start when: *Record is created* · Scope: Organization.
- **S1** *Create Record* → **Projet**:
  - Name = `Project ` + {Account Name (Account)}
  - Reference = {Account Number (Account)}
  - Phase = **Initiation**
  - Account = {Account (Account)}

> WMREF-22 creates a project in the Initiation phase: WMREF-21 is then triggered too, but only its S2 branch runs. This is intended (chain of workflows on a custom table).

## 5. Checks before export

1. The 23 workflows are in the WMReference solution; 22 activated, WMREF-20 as a draft.
2. Smoke test: create an account `WMRef smoke` (revenue 2,000,000, country France, with a primary contact) and check in *System Jobs* that the background workflows ran.
3. For WMREF-15: set the number of employees to `-1` and check that the record is blocked with the message.
4. Do not enter any real data (fictitious names, e-mails and phone numbers).

The corpus export tool (`DwmLab scan`) then reads the `WMREF-*` workflows read-only and writes one XAML file and one metadata file per workflow to `corpus/reference/`.

## 6. Differences found

To be completed during creation: label or option not found, behaviour different from this guide.

| Workflow | Step | Difference found | What was done instead |
| --- | --- | --- | --- |
| | | | |
