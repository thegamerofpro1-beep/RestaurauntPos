# Deleting Back Office tables

From version 14.1.5.15, select a table in **Back Office > Tables**, click **Delete**, and confirm. Open, closed, disabled, reserved and previously used tables can all be deleted. The existing Tables delete permission still applies.

Deletion removes the table from Back Office, normal new-order selection, layout editing and table exports. Existing open orders remain available in **Dine In Billing**, with the same waiter/operator visibility rules as before. Finish billing those orders normally. Refresh already-open selection screens to see the updated list.

Orders, paid/unpaid bills, invoice lines, reservations, waiter mappings and layout records are kept. The original table name stays reserved to keep those records linked; creating/importing another table with that exact name does not reuse it. This action does not cancel a bill, close kitchen orders, change stock or mark anything as paid.

## Implementation and old databases

`RestaurantPOS14/Tables/TableDeletion.vb` sets the original `R_Table.Status` field to `Deleted`. It does not physically delete the row. Original SQL schemas contain six inbound foreign keys, several with `ON DELETE CASCADE`; physically deleting the parent would either fail on existing order references or remove linked records. Keeping the parent key avoids both outcomes and needs no schema migration.

The status update and the existing `Logs` audit entry are one serializable transaction. Repeated or simultaneous deletions produce one effective deletion/audit entry. If the audit fails, the status update rolls back. Stale Activate/Deactivate actions exclude deleted rows. The selected original key, rather than an edited table-name textbox, identifies the row to delete.

`TableDeletion.VisibleStatusSql` controls management/export/editor visibility. Normal order selectors already require `Status='Activate'`. `BillingStatusSql` includes both active and deleted table keys, while the existing open/served/prepared order and waiter filters still apply. Historical receipts keep their original parent links. Upgrade all tills before reopening them, as old clients do not implement these safeguards.

## Verification

`build/phase3/TableDeletionSmoke.vb` creates a uniquely named disposable `CodexTableDeletion_*` database from the original table definitions and all six real table foreign keys. It covers open, closed and empty tables; Unicode/quoted labels; retained row snapshots; new-order/management exclusion; continued billing visibility; duplicate/missing rows; audit failure rollback; stale activation exclusion; and concurrent deletion. It never deletes tables in the customer database.
