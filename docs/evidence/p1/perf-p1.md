# P1 performance: 100,000 synthetic fields (AC-P1-02, R-NFR-01 preview)

1,000 objects, 100,000 fields, local SQL Server LocalDB, server-side query time (not browser rendering). Limit: 95th percentile under 2,000 ms.

| Query | Median ms | 95th percentile ms | Slowest ms |
|---|---:|---:|---:|
| Field list, first page | 84 | 137 | 137 |
| Field list, deep page (offset 99,000) | 101 | 130 | 130 |
| Field list, search by name | 631 | 882 | 882 |
| Field list, search by label (matches many) | 519 | 753 | 753 |
| Field list, sort by FieldName descending | 123 | 141 | 141 |
| Field list, sort by ObjectName descending | 290 | 328 | 328 |
| Field list, sort by FieldLabel descending | 628 | 804 | 804 |
| Field list, sort by Requirement descending | 467 | 647 | 647 |
| Field list, sort by ContainsPii descending | 592 | 619 | 619 |
| Field list, sort by RevisionState descending | 510 | 650 | 650 |
| Field list, one object's fields | 5 | 7 | 7 |
| Field list, filtered by classification | 110 | 126 | 126 |
| Field list, filtered by data type | 224 | 243 | 243 |
| Object list, first page | 2 | 9 | 9 |
| Object list, search | 5 | 7 | 7 |
| Object list, sort by owners | 13 | 19 | 19 |
| Object page: summary counts | 3 | 5 | 5 |
| Object page: tree (100 fields) | 5 | 10 | 10 |
| Object page: all-fields list (100 fields) | 5 | 10 | 10 |
| Reference data list with used-by counts: data types | 142 | 159 | 159 |
| Reference data list with used-by counts: classification | 86 | 102 | 102 |
| Reference data list with used-by counts: retention | 3 | 4 | 4 |
| Open one field | 74 | 122 | 122 |
