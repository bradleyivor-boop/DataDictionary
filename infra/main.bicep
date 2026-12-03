// Data Dictionary environment (ADR-0005, ADR-0019, ADR-0020). Draft: NOT validated or deployed.
// Bicep tooling was not available when this was written; run `az bicep build --file infra/main.bicep`
// and `az deployment group what-if` before first use and expect to correct API versions or property names.
//
// Deliberately NOT included yet (each needs an owner or Security decision):
//   - network isolation (private endpoints, VNet integration); SQL public access is therefore Disabled by default
//   - the shared Data Protection key store for multiple instances (ADR-0019, decision 2)
//   - Entra app registration and app roles (done in Entra, not here)
//   - the one-off database user for the web app identity (CREATE USER ... FROM EXTERNAL PROVIDER, run by the pipeline)
//   - backup, geo-replication and alert rules (RPO/RTO and region are pending in ADR-0017)

targetScope = 'resourceGroup'

@description('Environment this deployment is for. The application always runs with ASPNETCORE_ENVIRONMENT=Production so the dev identity can never start.')
@allowed(['test', 'uat', 'prod'])
param environmentName string

@description('Azure region. No default on purpose: the data-residency decision (ADR-0017) must be explicit.')
param location string

@description('Short prefix that makes resource names unique, 3 to 12 lower-case letters or digits.')
@minLength(3)
@maxLength(12)
param namePrefix string

@description('Display name of the Entra group that administers the SQL server (Entra-only authentication, no SQL logins).')
param sqlAdminGroupName string

@description('Object id of that Entra group.')
param sqlAdminGroupObjectId string

@description('Public network access to SQL. Disabled until private endpoints are designed.')
@allowed(['Disabled', 'Enabled'])
param sqlPublicNetworkAccess string = 'Disabled'

@description('App Service plan SKU. Two or more instances are needed to exercise the scale-out design.')
param appServiceSkuName string = 'P0v3'

@description('Number of web instances. Sticky sessions are on (ADR-0019).')
@minValue(1)
param appServiceInstanceCount int = 2

@description('Database service objective.')
param sqlDatabaseSkuName string = 'S1'

@description('Log retention in days. Placeholder until Privacy sets the audit and log retention periods (ADR-0014).')
@minValue(30)
param logRetentionDays int = 30

var baseName = '${namePrefix}-dd-${environmentName}'
var uniqueSuffix = take(uniqueString(resourceGroup().id), 6)
var sqlServerName = toLower('${baseName}-sql-${uniqueSuffix}')
var webAppName = toLower('${baseName}-web-${uniqueSuffix}')
var databaseName = 'DataDictionary'
var tags = {
  application: 'data-dictionary'
  environment: environmentName
  dataClassification: 'internal-metadata-only'
}

resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: '${baseName}-logs'
  location: location
  tags: tags
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: logRetentionDays
  }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: '${baseName}-ai'
  location: location
  kind: 'web'
  tags: tags
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logAnalytics.id
  }
}

resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: take('kv-${namePrefix}${environmentName}${uniqueSuffix}', 24)
  location: location
  tags: tags
  properties: {
    tenantId: subscription().tenantId
    sku: {
      family: 'A'
      name: 'standard'
    }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 90
    enablePurgeProtection: true
  }
}

resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: sqlServerName
  location: location
  tags: tags
  properties: {
    minimalTlsVersion: '1.2'
    publicNetworkAccess: sqlPublicNetworkAccess
    administrators: {
      administratorType: 'ActiveDirectory'
      principalType: 'Group'
      login: sqlAdminGroupName
      sid: sqlAdminGroupObjectId
      tenantId: subscription().tenantId
      azureADOnlyAuthentication: true
    }
  }
}

resource sqlDatabase 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer
  name: databaseName
  location: location
  tags: tags
  sku: {
    name: sqlDatabaseSkuName
  }
  properties: {
    collation: 'Latin1_General_100_CI_AS_SC'
  }
}

resource appServicePlan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: '${baseName}-plan'
  location: location
  tags: tags
  kind: 'linux'
  sku: {
    name: appServiceSkuName
    capacity: appServiceInstanceCount
  }
  properties: {
    reserved: true
  }
}

resource webApp 'Microsoft.Web/sites@2023-12-01' = {
  name: webAppName
  location: location
  tags: tags
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: appServicePlan.id
    httpsOnly: true
    clientAffinityEnabled: true // sticky sessions keep a Blazor Server circuit on one instance (ADR-0019)
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      http20Enabled: true
      alwaysOn: true
      webSocketsEnabled: true // SignalR
      appSettings: [
        {
          name: 'ASPNETCORE_ENVIRONMENT'
          value: 'Production'
        }
        {
          name: 'AllowedHosts'
          value: '${webAppName}.azurewebsites.net'
        }
        {
          name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
          value: appInsights.properties.ConnectionString
        }
        {
          // Managed identity sign-in to SQL: no password in configuration (D-15, D-17).
          name: 'ConnectionStrings__DataDictionary'
          value: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${databaseName};Authentication=Active Directory Default;Encrypt=True'
        }
      ]
    }
  }
}

output webAppName string = webApp.name
output webAppHostName string = webApp.properties.defaultHostName
output webAppPrincipalId string = webApp.identity.principalId
output keyVaultName string = keyVault.name
output sqlServerName string = sqlServer.name
