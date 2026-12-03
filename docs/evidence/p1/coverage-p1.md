# P1 coverage (unit, component, architecture and integration tests merged)

| Area | Lines | Line % | Gate | Branches | Branch % | Gate | Result |
|---|---:|---:|---:|---:|---:|---:|---|
| Domain | 872/889 | 98.1 | 95 | 392/404 | 97 | 90 | met |
| Application | 282/282 | 100 | 90 | 87/94 | 92.6 | 85 | met |
| Infrastructure | 495/535 | 92.5 | 75 | 70/98 | 71.4 |  | met |
| Domain + Application + Infrastructure | 1649/1706 | 96.7 | 85 | 549/596 | 92.1 |  | met |
| Web (reported only) | 235/3232 | 7.3 |  | 94/241 | 39 |  | n/a |

## Least covered files (Domain, Application, Infrastructure)

| File | Lines | Covered | % |
|---|---:|---:|---:|
| DataDictionary.Infrastructure\Persistence\CatalogueStore.cs | 99 | 74 | 74.7 |
| DataDictionary.Infrastructure\Persistence\AuditStampInterceptor.cs | 25 | 19 | 76 |
| DataDictionary.Domain\Catalogues\RetentionSchedule.cs | 25 | 23 | 92 |
| DataDictionary.Domain\Dictionary\ObjectOwnership.cs | 26 | 24 | 92.3 |
| DataDictionary.Infrastructure\Persistence\ObjectStore.cs | 78 | 73 | 93.6 |
| DataDictionary.Infrastructure\Persistence\DataDictionaryDbContext.cs | 17 | 16 | 94.1 |
| DataDictionary.Domain\Dictionary\DictionaryItem.cs | 77 | 74 | 96.1 |
| DataDictionary.Domain\Dictionary\ItemRules.cs | 243 | 235 | 96.7 |
| DataDictionary.Domain\Dictionary\DictionaryObject.cs | 103 | 101 | 98.1 |
| DataDictionary.Infrastructure\Persistence\CompositionStore.cs | 10 | 10 | 100 |
| DataDictionary.Infrastructure\Persistence\ItemConfigurations.cs | 75 | 75 | 100 |
| DataDictionary.Infrastructure\Persistence\CatalogueConfigurations.cs | 46 | 46 | 100 |
| DataDictionary.Infrastructure\Persistence\ItemMapping.cs | 70 | 70 | 100 |
| DataDictionary.Infrastructure\Persistence\ItemStore.cs | 17 | 17 | 100 |
| DataDictionary.Domain\Dictionary\ObjectContent.cs | 8 | 8 | 100 |
