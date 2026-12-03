# P1 coverage (unit, component, architecture and integration tests merged)

| Area | Lines | Line % | Gate | Branches | Branch % | Gate | Result |
|---|---:|---:|---:|---:|---:|---:|---|
| Domain | 863/880 | 98.1 | 95 | 378/390 | 96.9 | 90 | met |
| Application | 277/277 | 100 | 90 | 87/94 | 92.6 | 85 | met |
| Infrastructure | 493/533 | 92.5 | 75 | 70/98 | 71.4 |  | met |
| Domain + Application + Infrastructure | 1633/1690 | 96.6 | 85 | 535/582 | 91.9 |  | met |
| Web (reported only) | 235/3228 | 7.3 |  | 94/231 | 40.7 |  | n/a |

## Least covered files (Domain, Application, Infrastructure)

| File | Lines | Covered | % |
|---|---:|---:|---:|
| DataDictionary.Infrastructure\Persistence\CatalogueStore.cs | 99 | 74 | 74.7 |
| DataDictionary.Infrastructure\Persistence\AuditStampInterceptor.cs | 25 | 19 | 76 |
| DataDictionary.Domain\Catalogues\RetentionSchedule.cs | 25 | 23 | 92 |
| DataDictionary.Domain\Dictionary\ObjectOwnership.cs | 26 | 24 | 92.3 |
| DataDictionary.Infrastructure\Persistence\ObjectStore.cs | 77 | 72 | 93.5 |
| DataDictionary.Infrastructure\Persistence\DataDictionaryDbContext.cs | 17 | 16 | 94.1 |
| DataDictionary.Domain\Dictionary\DictionaryItem.cs | 77 | 74 | 96.1 |
| DataDictionary.Domain\Dictionary\ItemRules.cs | 235 | 227 | 96.6 |
| DataDictionary.Domain\Dictionary\DictionaryObject.cs | 103 | 101 | 98.1 |
| DataDictionary.Infrastructure\Persistence\CompositionStore.cs | 10 | 10 | 100 |
| DataDictionary.Infrastructure\Persistence\ItemConfigurations.cs | 74 | 74 | 100 |
| DataDictionary.Infrastructure\Persistence\CatalogueConfigurations.cs | 46 | 46 | 100 |
| DataDictionary.Infrastructure\Persistence\ItemMapping.cs | 69 | 69 | 100 |
| DataDictionary.Infrastructure\Persistence\ItemStore.cs | 17 | 17 | 100 |
| DataDictionary.Domain\Dictionary\ObjectContent.cs | 8 | 8 | 100 |
