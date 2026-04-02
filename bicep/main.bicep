// ADOm8 Dynatrace Capability Pack — Infrastructure
// Deploys Service Bus, Key Vault secrets, App Service Plan, and Function App.
// If existingServiceBusNamespace is empty a new Standard-tier namespace is created.

@description('Name of an existing Service Bus namespace to reuse. Leave empty to create a new one.')
param existingServiceBusNamespace string = ''

@description('Azure region for all new resources.')
param location string = resourceGroup().location

@description('Base URL of the ADOm8 core ingestion API (e.g. https://adom8-core.azurewebsites.net).')
@secure()
param adom8IngestionUrl string

@description('Deployment environment tag (prod, staging, dev).')
param environment string = 'prod'

// ---------------------------------------------------------------------------
// Variables
// ---------------------------------------------------------------------------

var baseName = 'adom8-dynatrace-${environment}'
var createNewNamespace = empty(existingServiceBusNamespace)
var serviceBusNamespaceName = createNewNamespace ? '${replace(baseName, \'-\', \'\')}sb' : existingServiceBusNamespace
var topicName = 'adom8-incidents'
var subscriptionName = 'adom8'
var sendPolicyName = 'dynatrace-send'
var listenPolicyName = 'adom8-listen'
var keyVaultName = '${take(replace(baseName, \'-\', \'\'), 18)}kv'
var appServicePlanName = '${baseName}-plan'
var functionAppName = '${baseName}-func'
var storageAccountName = '${take(replace(baseName, \'-\', \'\'), 18)}sa'

// ---------------------------------------------------------------------------
// Service Bus Namespace (conditional)
// ---------------------------------------------------------------------------

resource newServiceBusNamespace 'Microsoft.ServiceBus/namespaces@2022-10-01-preview' = if (createNewNamespace) {
  name: serviceBusNamespaceName
  location: location
  sku: {
    name: 'Standard'
    tier: 'Standard'
  }
  properties: {}
}

resource existingServiceBusNs 'Microsoft.ServiceBus/namespaces@2022-10-01-preview' existing = if (!createNewNamespace) {
  name: existingServiceBusNamespace
}

// Use a union to reference whichever namespace exists
var sbNamespace = createNewNamespace ? newServiceBusNamespace : existingServiceBusNs

// ---------------------------------------------------------------------------
// Service Bus Topic
// ---------------------------------------------------------------------------

resource serviceBusTopic 'Microsoft.ServiceBus/namespaces/topics@2022-10-01-preview' = {
  parent: sbNamespace
  name: topicName
  properties: {
    defaultMessageTimeToLive: 'P14D'
    enablePartitioning: false
    requiresDuplicateDetection: false
  }
}

// ---------------------------------------------------------------------------
// Subscription
// ---------------------------------------------------------------------------

resource serviceBusSubscription 'Microsoft.ServiceBus/namespaces/topics/subscriptions@2022-10-01-preview' = {
  parent: serviceBusTopic
  name: subscriptionName
  properties: {
    lockDuration: 'PT5M'
    maxDeliveryCount: 10
    deadLetteringOnMessageExpiration: true
    requiresSession: false
  }
}

// ---------------------------------------------------------------------------
// Shared Access Policies
// ---------------------------------------------------------------------------

resource sendPolicy 'Microsoft.ServiceBus/namespaces/topics/authorizationRules@2022-10-01-preview' = {
  parent: serviceBusTopic
  name: sendPolicyName
  properties: {
    rights: ['Send']
  }
}

resource listenPolicy 'Microsoft.ServiceBus/namespaces/topics/authorizationRules@2022-10-01-preview' = {
  parent: serviceBusTopic
  name: listenPolicyName
  properties: {
    rights: ['Listen']
  }
}

// ---------------------------------------------------------------------------
// Storage Account (required by Function App)
// ---------------------------------------------------------------------------

resource storageAccount 'Microsoft.Storage/storageAccounts@2023-01-01' = {
  name: storageAccountName
  location: location
  sku: {
    name: 'Standard_LRS'
  }
  kind: 'StorageV2'
  properties: {
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    supportsHttpsTrafficOnly: true
  }
}

// ---------------------------------------------------------------------------
// Key Vault
// ---------------------------------------------------------------------------

resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: keyVaultName
  location: location
  properties: {
    sku: {
      family: 'A'
      name: 'standard'
    }
    tenantId: subscription().tenantId
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 90
    enabledForTemplateDeployment: false
  }
}

resource sbSendConnStringSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'ServiceBus--DynatraceSendConnectionString'
  properties: {
    value: sendPolicy.listKeys().primaryConnectionString
  }
}

resource sbListenConnStringSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'ServiceBus--ADOm8ListenConnectionString'
  properties: {
    value: listenPolicy.listKeys().primaryConnectionString
  }
}

resource ingestionUrlSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'ADOm8--IngestionUrl'
  properties: {
    value: adom8IngestionUrl
  }
}

// ---------------------------------------------------------------------------
// App Service Plan (Consumption / Flex consumption)
// ---------------------------------------------------------------------------

resource appServicePlan 'Microsoft.Web/serverfarms@2023-01-01' = {
  name: appServicePlanName
  location: location
  sku: {
    name: 'Y1'
    tier: 'Dynamic'
  }
  properties: {}
}

// ---------------------------------------------------------------------------
// Function App
// ---------------------------------------------------------------------------

resource functionApp 'Microsoft.Web/sites@2023-01-01' = {
  name: functionAppName
  location: location
  kind: 'functionapp'
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: appServicePlan.id
    httpsOnly: true
    siteConfig: {
      netFrameworkVersion: 'v8.0'
      appSettings: [
        {
          name: 'AzureWebJobsStorage'
          value: 'DefaultEndpointsProtocol=https;AccountName=${storageAccount.name};AccountKey=${storageAccount.listKeys().keys[0].value};EndpointSuffix=core.windows.net'
        }
        {
          name: 'FUNCTIONS_EXTENSION_VERSION'
          value: '~4'
        }
        {
          name: 'FUNCTIONS_WORKER_RUNTIME'
          value: 'dotnet-isolated'
        }
        {
          name: 'ServiceBusConnection'
          value: '@Microsoft.KeyVault(SecretUri=${sbListenConnStringSecret.properties.secretUri})'
        }
        {
          name: 'ADOM8_INGESTION_URL'
          value: '@Microsoft.KeyVault(SecretUri=${ingestionUrlSecret.properties.secretUri})'
        }
      ]
    }
  }
}

// ---------------------------------------------------------------------------
// Key Vault RBAC — grant Function App identity "Key Vault Secrets User"
// ---------------------------------------------------------------------------

var kvSecretsUserRoleId = '4633458b-17de-408a-b874-0445c86b69e6'

resource kvFunctionAppRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(keyVault.id, functionApp.id, kvSecretsUserRoleId)
  scope: keyVault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', kvSecretsUserRoleId)
    principalId: functionApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// ---------------------------------------------------------------------------
// Outputs
// ---------------------------------------------------------------------------

output functionAppName string = functionApp.name
output functionAppHostname string = functionApp.properties.defaultHostName
output serviceBusNamespaceName string = sbNamespace.name
output keyVaultName string = keyVault.name
output dynatraceSendConnectionStringSecretUri string = sbSendConnStringSecret.properties.secretUri
