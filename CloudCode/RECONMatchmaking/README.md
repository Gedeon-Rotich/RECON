# RECON Cloud Code admission module

This folder contains the C# Cloud Code module source for `ClaimAdmissionCredential`:

- `RECONAdmissionCredentialModule.cs`

## Add to a Cloud Code module project

Use Unity's current Cloud Code C# module project scaffold and deployment workflow, then include this source file in that project. The module requires the Cloud Code Core and Cloud Code APIs packages, including the Game API client extension used by `config.AddGameApiClient()`. Use the package versions supported by the selected Unity Cloud Code environment rather than copying arbitrary versions into the Unity game manifest.

The module function uses:
- `IExecutionContext.PlayerId` as the authenticated caller identity.
- `IExecutionContext.ServiceToken` to retrieve the official Matchmaker result.
- `IGameApiClient.SecretManager.GetSecret` to retrieve the signing key.

Official setup references:
- https://docs.unity.com/en-us/cloud-code/3.2/modules
- https://docs.unity.com/en-us/cloud-code/3.2/modules/how-to-guides/token-support
- https://docs.unity.com/en-us/services/secret-manager/tutorials/integrations/cloud-code/modules

## Configure the signing secret

Create a Secret Manager secret named `RECON_ADMISSION_HMAC_SECRET` containing at least 32 cryptographically random bytes. Grant Cloud Code access to the secret. Inject the exact same value into the Edgegap dedicated-server environment under the same variable name. Keep the secret out of source control, the Android build, and all logs.

## Endpoint and access control

Deploy the module endpoint as `ClaimAdmissionCredential`. Configure access control so only authenticated Unity players can invoke it. The caller supplies only the assigned `matchId`; the module obtains the caller's player ID from the authenticated execution context and verifies that ID appears exactly once in Matchmaker's stored results before signing a credential.

Response fields are lower camel case:
- `version`
- `matchId`
- `playerId`
- `expiresAtUnixSeconds`
- `credential`

The client must pass `playerId`, `credential`, and `expiresAtUnixSeconds` to `RECONConnectionCredentials.SetAdmissionCredential(...)` before connecting.

## Deployment status

Source only. The module project scaffold, package restore, deployment, Secret Manager access grant, endpoint access policy, and live Matchmaker tests have not yet been performed.
