# Deployment

Use a Linux .NET 10 Azure App Service with HTTPS Only and an Azure SQL database. Production uses a B1 plan with Always On enabled and a provisioned Azure SQL Basic database. Use separate apps and databases for staging and production if quota permits.

For each app set ASPNETCORE_ENVIRONMENT to Production. Allow the app's outbound addresses in SQL networking. Set ConnectionStrings__Desk to an encrypted connection string with certificate validation and migration permissions. Set SigningKey to 32 random bytes encoded as Base64. Set AdminEmail and AdminPassword privately for initial provisioning. Startup applies SQL migrations and creates the administrator. Remove AdminPassword after the first successful login and save a profile recovery code.

Create the production GitHub environment. For a separate staging app, create a staging environment as well. For each, grant an Azure managed identity Website Contributor on the corresponding app and federate it with that GitHub environment on SomilSahu07/EventDesk. Configure environment variables APP_NAME, CLIENT_ID, TENANT_ID and SUBSCRIPTION_ID. From Actions manually run Build EventDesk on main and select the target. Verify the deployed domain and /health. Check App Service Log Stream for startup errors.

## GitHub identity for this repository

Use issuer `https://token.actions.githubusercontent.com` and audience `api://AzureADTokenExchange`. For this repository, the expected default subjects include the owner and repository IDs. Match the environment name and case exactly. Use a custom subject field in Azure if its wizard generates a name-only value. [GitHub OIDC reference](https://docs.github.com/en/actions/reference/security/oidc#immutable-subject-claims)

| Environment | Expected subject |
| --- | --- |
| staging | `repo:SomilSahu07@364558536/EventDesk@1482705046:environment:staging` |
| production | `repo:SomilSahu07@364558536/EventDesk@1482705046:environment:production` |

Production starts with an empty catalog. Register the organiser, assign their role through Members and publish events. Production passwords require ten or more characters with mixed case, digits and a symbol. Use distinct private credentials and signing keys per environment.

# Demo steps

1. Register a participant, keep the recovery code off screen and show the profile.
2. As Super Admin, assign an organiser role to another registered member and set reminder hours.
3. As organiser, create a one-seat event for tomorrow and publish it.
4. In separate tabs book the seat and join the waitlist. Cancel the first ticket and show the promoted ticket and inbox alert.
5. Check in the participant from the roster and inspect attendance totals.
6. Show the pull request, passing workflow, deployed URL and database health. Capture the Azure app and database overview, deployment run and live booking without credentials.
