using Aspire.Hosting.Dotnet;

var builder = DistributedApplication.CreateBuilder(args);

const string IDENTITY_PROVIDER = "idp";

IResourceBuilder<DotnetProjectResource>? idp = null;
IResourceBuilder<DotnetProjectResource>? ui = null;
IResourceBuilder<DotnetProjectResource>? api = null;
IResourceBuilder<DotnetProjectResource>? migrationServiceIdp = null;

var stsOidcWebClientPublicPemBase64 = builder.AddParameter("StsOidcWebClientPublicPemBase64");
var webOidcClientPrivatePemBase64 = builder.AddParameter("WebOidcClientPrivatePemBase64", secret: true);
var webOidcClientPublicPemBase64 = builder.AddParameter("WebOidcClientPublicPemBase64");
var webDpopClientPrivatePemBase64 = builder.AddParameter("WebDpopClientPrivatePemBase64", secret: true);
var webDpopClientPublicPemBase64 = builder.AddParameter("WebDpopClientPublicPemBase64");

var stsSigningPrivatePemBase64 = builder.AddParameter("StsSigningPrivatePemBase64", secret: true);
var stsSigningPublicPemBase64 = builder.AddParameter("StsSigningPublicPemBase64");

var webOidcClientId = builder.AddParameter("WebOidcClientId");
var webOidcClientSecret = builder.AddParameter("WebOidcClientSecret", secret: true);

var env = builder.AddAzureContainerAppEnvironment("env");

var sqlServer = builder.AddAzureSqlServer("sqlserver")
    .ConfigureInfrastructure(infra => // Add when deploying
    {
        var resources = infra.GetProvisionableResources();

        foreach (var dbRes in resources.OfType<Azure.Provisioning.Sql.SqlDatabase>())
        {
            dbRes.Sku = new Azure.Provisioning.Sql.SqlSku()
            {
                Tier = "Basic",
                Name = "Basic",
                Capacity = 5
            };
            dbRes.UseFreeLimit = false;
        }
    });

var databaseIdp = sqlServer.AddDatabase("db-idp", "Idp");

var mailjetApiSecret = builder.AddParameter("MailjetApiSecret", secret: true);
var mailjetApiKey = builder.AddParameter("MailjetApiKey", secret: true);

var sendGridApiKey = builder.AddParameter("SendGridApiKey", secret: true);
var notificationFromEmail = builder.AddParameter("NotificationFromEmail");

var mailomatApiKey = builder.AddParameter("MailomatApiKey", secret: true);

#pragma warning disable ASPIREDOTNETPROJECT001
migrationServiceIdp = builder.AddDotnetProject("migrations-idp", "../Idp.Domain.Migrations/Idp.Domain.Migrations.csproj")
    .WithReference(databaseIdp)
    .WaitFor(sqlServer);
#pragma warning restore ASPIREDOTNETPROJECT001

// OIDC web endpoints
var webOidcAuthority = builder.AddParameter("WebOidcAuthority");
var uiUrl = builder.AddParameter("UiUrl");

#pragma warning disable ASPIREDOTNETPROJECT001
idp = builder.AddDotnetProject(IDENTITY_PROVIDER, "../Idp/Idp.csproj")
    .WithExternalHttpEndpoints()
    .WithReference(databaseIdp)
    .WaitForCompletion(migrationServiceIdp)
    .WithEnvironment("WebOidcAuthority", webOidcAuthority)
    .WithEnvironment("UiUrl", uiUrl)
    .WithEnvironment("WebOidcClientId", webOidcClientId)
    .WithEnvironment("WebOidcClientSecret", webOidcClientSecret)
    .WithEnvironment("StsOidcWebClientPublicPemBase64", stsOidcWebClientPublicPemBase64)
    .WithEnvironment("StsSigningPrivatePemBase64", stsSigningPrivatePemBase64)
    .WithEnvironment("StsSigningPublicPemBase64", stsSigningPublicPemBase64)
    .WithEnvironment("MailomatApiKey", mailomatApiKey)
    .WithHttpHealthCheck("/healthcheck");
#pragma warning restore ASPIREDOTNETPROJECT001

if (builder.ExecutionContext.IsRunMode)
{
    var password = builder.AddParameter("sql-password", secret: true);
    sqlServer.RunAsContainer(container =>
    {
        container.WithDataVolume();
        container.WithHostPort(50001);
        container.WithPassword(password);
    });
}

#pragma warning disable ASPIREDOTNETPROJECT001
api = builder.AddDotnetProject("api-service", "../WebApi/WebApi.csproj")
    .WithExternalHttpEndpoints()
    .WithEnvironment("WebOidcAuthority", webOidcAuthority)
    .WithHttpHealthCheck("/health")
    .WaitFor(idp);
#pragma warning restore ASPIREDOTNETPROJECT001

#pragma warning disable ASPIREDOTNETPROJECT001
ui = builder.AddDotnetProject("ui", "../UI/Ui.csproj")
    .WithExternalHttpEndpoints()
    .WithEnvironment("WebOidcClientId", webOidcClientId)
    .WithEnvironment("WebOidcAuthority", webOidcAuthority)
    .WithEnvironment("WebOidcClientSecret", webOidcClientSecret)
    .WithEnvironment("WebOidcClientPrivatePemBase64", webOidcClientPrivatePemBase64)
    .WithEnvironment("WebOidcClientPublicPemBase64", webOidcClientPublicPemBase64)
    .WithEnvironment("WebDpopClientPrivatePemBase64", webDpopClientPrivatePemBase64)
    .WithEnvironment("WebDpopClientPublicPemBase64", webDpopClientPublicPemBase64)
    .WithHttpHealthCheck("/health")
    .WithReference(api)
    .WaitFor(idp);
#pragma warning restore ASPIREDOTNETPROJECT001

builder.Build().Run();
