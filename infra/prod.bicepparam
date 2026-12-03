using 'main.bicep'

// Values come from the environment so nothing environment-specific is committed.
// Required: AZURE_REGION, NAME_PREFIX, SQL_ADMIN_GROUP_NAME, SQL_ADMIN_GROUP_OBJECT_ID
param environmentName = 'prod'
param location = readEnvironmentVariable('AZURE_REGION')
param namePrefix = readEnvironmentVariable('NAME_PREFIX')
param sqlAdminGroupName = readEnvironmentVariable('SQL_ADMIN_GROUP_NAME')
param sqlAdminGroupObjectId = readEnvironmentVariable('SQL_ADMIN_GROUP_OBJECT_ID')
