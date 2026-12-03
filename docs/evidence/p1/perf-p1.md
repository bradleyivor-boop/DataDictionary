# P1 performance: 100,000 synthetic fields (AC-P1-02, R-NFR-01 preview)

1,000 objects, 100,000 fields, local SQL Server LocalDB, server-side query time (not browser rendering). Limit: 95th percentile under 2,000 ms.

| Query | Median ms | 95th percentile ms | Slowest ms |
|---|---:|---:|---:|
| Field list, first page | 69 | 89 | 89 |
| Field list, deep page (offset 99,000) | 82 | 94 | 94 |
| Field list, search by name | 483 | 592 | 592 |
| Field list, search by label (matches many) | 495 | 680 | 680 |
| Field list, sort by FieldName descending | 119 | 150 | 150 |
| Field list, sort by ObjectName descending | 221 | 236 | 236 |
| Field list, sort by FieldLabel descending | 482 | 554 | 554 |
| Field list, sort by Requirement descending | 453 | 580 | 580 |
| Field list, sort by ContainsPii descending | 423 | 452 | 452 |
| Field list, sort by RevisionState descending | 427 | 477 | 477 |
| Field list, one object's fields | 4 | 7 | 7 |
| Field list, filtered by classification | 79 | 84 | 84 |
| Field list, filtered by data type | 165 | 176 | 176 |
| Object list, first page | 4 | 8 | 8 |
| Object list, search | 7 | 8 | 8 |
| Object list, sort by owners | 20 | 30 | 30 |
| Object page: summary counts | 4 | 8 | 8 |
| Object page: tree (100 fields) | 5 | 7 | 7 |
| Object page: all-fields list (100 fields) | 6 | 8 | 8 |
| Reference data list with used-by counts: data types | 145 | 192 | 192 |
| Reference data list with used-by counts: classification | 75 | 88 | 88 |
| Reference data list with used-by counts: retention | 2 | 4 | 4 |
| Open one field | 74 | 85 | 85 |
