# Dine In Billing GDI+ button failure

Release 14.1.5.16 addresses the 31 October 2026 report from the updated customer installation. The supplied stack ends in `Graphics.DrawString` called by `CButtonLib.CButton.OnPaint`.

## Reproduced causes

The old billing-list query appended every historical ODN for the table to a button caption, including closed orders and other operators' tickets. On the local x86 runtime, a 32,810-character caption reproduced the exact `ExternalException: A generic error occurred in GDI+` and the same vendor DrawString stack. Growth of historical data can therefore explain an intermittent failure that was absent in the older test backup. The customer's current database was not accessed to measure its particular caption lengths.

`Tables/BillingTableButtons.vb` now reads a preview of at most eight current order numbers for the matching table/operator. Its complete caption is at most 256 characters, including an open-order count when the preview is incomplete. SQL XML is decoded before display. Each table/operator group remains present; shortening this preview does not limit the separate query that loads current items for billing. Closed orders are not deleted or updated.

The full table label is stored in button Tag. Selection uses that identity, not a substring of the visible caption. Display-only length limits and newline normalization cannot redirect billing to another table. Quoted and Unicode table labels use the existing escaped Unicode SQL-literal boundary in the legacy selection query. Waiters retain the existing operator filter; deleted-table open orders remain available for settlement.

A separate probe reproduced an additional `DrawString` failure caused by `ImageResources.SetFont`. WinForms retained the original Font when assigned an equal-valued replacement, while the cleanup helper disposed that original instance. The helper now tracks `control.Font` after assignment, retains the accepted owned instance and disposes unused incoming fonts. It does not claim ownership of a borrowed/inherited font. Genuine replacements and control disposal still release owned fonts.

The vendor DLL is unchanged. The fix does not swallow paint exceptions or alter customer order statuses to reduce history.

## Regression coverage

- `ButtonFontLifetimeSmoke.vb`: direct painting after equal/different/same-reference font changes, resetting to inherited defaults, parent-font preservation, and 2,000 theme/mouse-press cycles. Direct CButton painting is used so WinForms cannot hide an exception behind a red cross.
- `BillingTableButtonsSmoke.vb`: original SQL table definitions in an automatically named disposable `CodexBillingButtons_*` database; 4,000 old tickets, current open/served/prepared tickets, deleted/disabled tables, another operator, XML characters and quoted/Unicode/newline labels. It checks bounded captions, all current-order counts and unchanged full row snapshots. Oversized input is also tested independently of SQL field lengths.
- `TableResourceRegression.vb`: applies equal-valued font changes to the actual table controls before direct painting during repeated table/floor/editor/billing refreshes.
- `AllScreenResourceRegression.vb`: includes a non-empty CButton in its repeated theme checks, in addition to the existing forms, lists, kitchen, graphics and report tests.

## Deploying the fix

Close the POS on all tills and install the 14.1.5.16 combined setup. Confirm the executable's File Properties > Details shows 14.1.5.16, then reopen it. Use the customer's current live database or latest backup; do not replace newer sales with the September development fixture. No schema migration is added by this release.

At the customer PC, check the affected Dine In Billing table, existing receipt reprints and the normal terminal devices. This change is tested against the isolated restored backup and synthetic long-history data; it is not a claim that every possible GDI/device failure has been eliminated.
