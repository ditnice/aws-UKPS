# Seed scripts

On-demand Playwright scripts that create data on a deployed environment. They are not tests: the
e2e suite (`tests/e2e`) never includes them, and they only run through `playwright.seed.config.ts`.

## Usability-testing records

`create-usability-records.seed.ts` creates the Phase B usability-testing medicine records. It
signs in through the UI and fills in the form with the answers in `usability-record.data.ts`, which
come from the "UKPS- Phase B Mock Record for Usability Testing" spreadsheet.

Each record is left as a **draft**:

- **Completed:** Names and identifiers, Indication details, Development background, MHRA procedure
  and dates, HTA and launch, Orphan/ATMP, PIM/EAMS.
- **Not yet started:** Clinical trials and every service readiness task.
- The UK submission date (September 2029) is after the UK licence date (January to March 2029) on
  purpose. Check your answers shows "UK regulatory submission date must be before the UK licence
  date".

After filling each record, the script checks its task statuses and that this error is present, and
fails if either doesn't match.

### Running it

From `frontend/`, for example against the Test environment (`https://test.ukps.nice.org.uk`) as
the user-research Champion user:

```bash
PLAYWRIGHT_BASE_URL=https://test.ukps.nice.org.uk \
PLAYWRIGHT_AUTHENTICATED_ORIGINS=https://test.ukps.nice.org.uk \
SEED_ROLE=Champion \
E2E_CHAMPION_EMAIL='user.research@test.ukps.nice.org.uk' \
E2E_CHAMPION_PASSWORD='...' \
E2E_CHAMPION_TOTP_SECRET='...' \
E2E_CHAMPION_ORGANISATION_ID=4 \
RECORD_COUNT=5 \
pnpm seed:usability-records
```

`SEED_ROLE` must match the account's actual role, and the variable names follow it
(`E2E_CHAMPION_*` for Champion, `E2E_STANDARD_*` for Standard). If they don't match, sign-in
succeeds but the script stops with "The saved session must match the role project", before
creating anything.

To avoid typing secrets on the command line, put the variables in `frontend/.env`, which the script
reads. Don't commit that file with real credentials.

For a first run on a new environment, use `RECORD_COUNT=1` and add `--headed` to watch it go
through each page. If the environment's reference data or label wording differs from the code, the
failure names the page it stopped on.

### Environment variables

| Variable                                  | Purpose                                                                                                                                                                                                                   |
| ----------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `PLAYWRIGHT_BASE_URL`                     | The environment to create the records on. Required.                                                                                                                                                                       |
| `PLAYWRIGHT_AUTHENTICATED_ORIGINS`        | Origins the script may send credentials to. The default only allows dev, so set it for any other environment, or the script stops before signing in.                                                                      |
| `SEED_ROLE`                               | `Standard` (default) or `Champion`. Super users can't create records.                                                                                                                                                     |
| `E2E_<ROLE>_EMAIL`, `E2E_<ROLE>_PASSWORD` | The user's sign-in, for example `E2E_STANDARD_EMAIL`.                                                                                                                                                                     |
| `E2E_<ROLE>_TOTP_SECRET`                  | The base32 MFA secret key the authenticator app was set up with, **not** a 6-digit code. If the account's MFA was set up by scanning a QR code, get the key from whoever set it up, or set MFA up again and keep the key. |
| `E2E_<ROLE>_ORGANISATION_ID`              | The organisation to create the records in. It's the number in `/portal/organisations/{id}/records` when that user is signed in. `E2E_ORGANISATION_ID` is used if this isn't set.                                          |
| `RECORD_COUNT`                            | How many records to create. Default 1.                                                                                                                                                                                    |
| `RECORD_NUMBER_FROM`                      | The number in the first record's title suffix, " (P1)". Default 1. Use it to add more records later without repeating a title, for example `6` to start at " (P6)".                                                       |

### If a run fails

Each record's ID is printed as soon as it's created, so a half-filled draft can be found and
discarded from its task list. The trace and screenshot are saved in `test-results/seed`. Nothing is
retried, as a retry would create duplicate records.

### Notes on the answers

- **ATMP:** the spreadsheet doesn't answer "Is this product classified as an ATMP in the EU?", but
  the task needs an answer to be completed. It's answered **No**, as the question has no "No
  submission intended" option. It's one line in `usability-record.data.ts` if you want something
  else.
- **Second date error:** the launch date (July to September 2029) overlaps the September 2029
  submission date, so a second date-order error may also show on Check your answers. The script
  doesn't check for it.
- **Reference data:** BNF chapters and therapeutic areas are matched by code (10 / 10.1, 5,
  19 / 19.2), not by ID, as IDs differ between environments. If the environment doesn't have that
  reference data, the script fails with a clear message.
