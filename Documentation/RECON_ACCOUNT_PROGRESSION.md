# RECON Account Progression

## XP award rules (initial tuning)

| Result | XP |
|---|---:|
| Completed match participation | 100 |
| Each credited kill | 50 (maximum 20 kills credited) |
| 1st place | 250 |
| 2nd-3rd place | 175 |
| 4th-5th place | 125 |
| 6th-10th place | 75 |
| 11th place or lower | 25 |

The maximum award is 1,350 XP per match. The participant batch is built from the trusted dedicated-server admission roster and is generation-fenced. A non-empty match cannot be closed until its complete participant batch matches the completion report. XP ledger writes, account totals, level changes, match closure and cleanup queue writes share one database transaction. A unique database key on match, environment and player prevents duplicate rewards on retries.

## Level curve

Level 1 begins at zero XP. Level 2 requires 500 total XP. Each next level costs 250 more XP than the preceding level. Maximum level is 100. At maximum level the account can continue accumulating XP, but the level and progress bar remain capped.

## Player-facing integration

The lobby Account / Callsign panel now also displays account level, total XP and a progress bar to the next level. It reads this data through the authenticated Cloud Code profile endpoint. The client cannot set XP or level.

## Deployment and validation

1. Back up PostgreSQL.
2. Apply migration 008 after migration 007.
3. Deploy the updated coordinator and Cloud Code profile module.
4. Run a non-production match with a known result; verify XP formula and one ledger entry per participant.
5. Retry the same match completion; verify totals do not increase.
6. Open the profile screen and verify total XP, level and progress.

No XP has been awarded to live accounts by this source change. Cosmetics, premium currency, seasonal rewards, XP boosts and progression-based matchmaking are not part of this milestone.
