using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.Hosting;

var builder = DistributedApplication.CreateBuilder(args);

// Per-app prefix from the AppHost assembly name (e.g. GhaylAI.AppHost -> ghaylai); namespaces Docker volumes + resource names so multiple GhaylAI apps don't clash.
#pragma warning disable CA1308 // resource + volume names are conventionally lowercase
var appPrefix = (builder.Configuration["LocalResources:Prefix"] ?? builder.Environment.ApplicationName)
    .Replace(".AppHost", string.Empty, StringComparison.OrdinalIgnoreCase)
    .Replace('.', '-')
    .ToLowerInvariant();
#pragma warning restore CA1308

// Register optional administration tools only for a local Development run.
var localDevelopment = builder.ExecutionContext.IsRunMode && builder.Environment.IsDevelopment();
var lifetime = builder.Configuration["LocalResources:Lifetime"] == "Session"
    ? ContainerLifetime.Session : ContainerLifetime.Persistent;
var postgresServer = builder.AddPostgres("postgres")
    .WithEnvironment("POSTGRES_INITDB_ARGS", "--encoding=UTF8 --locale=C --locale-provider=icu --icu-locale=en-US-u-ka-shifted")
    .WithDataVolume($"{appPrefix}-postgres18-alpine-data")
    .WithLifetime(lifetime);

// Build the pinned image from the distributed sources on a clean Docker host.
postgresServer.WithDockerfile("../../../deploy/docker/postgres");

if (localDevelopment && bool.TryParse(builder.Configuration["DevelopmentTools:PgAdmin"], out bool enablePgAdmin) && enablePgAdmin)
{
    postgresServer.WithPgAdmin(pa => pa
        .WithImageTag("9.19.0")
        .WithDockerfile("../../../deploy/docker/maintenance", stage: "pgadmin")
        .WithHostPort(5050));
}

var postgres = postgresServer.AddDatabase("ghaylai-db");

// Warm pooled-connection floor for the long-running API — Npgsql's default Minimum Pool Size of 0 lets the pool drain to cold, so /health/ready's ~10 concurrent DbContext checks cold-open a cohort at once and intermittently stall the probe; a floor keeps connections warm for reuse.
var apiPgConnection = ReferenceExpression.Create(
    $"{postgres.Resource.ConnectionStringExpression};Minimum Pool Size=5");

// Valkey (BSD-3 Redis fork) as a plain container: Aspire 13.4.0 AddRedis() forces TLS-by-default in run mode and never materializes the container, so we drop to plain RESP over TCP. Name stays "redis" so config keys don't churn.
var redis = builder.AddContainer("redis", "valkey/valkey", "9.2.1-alpine")
    .WithDockerfile("../../../deploy/docker/maintenance", stage: "valkey-alpine")
    .WithEndpoint(targetPort: 6379, scheme: "tcp", name: "tcp")
    .WithVolume($"{appPrefix}-redis-data", "/data")
    .WithLifetime(lifetime);

var redisEndpoint = redis.GetEndpoint("tcp");
var redisConnectionString = ReferenceExpression.Create(
    $"{redisEndpoint.Property(EndpointProperty.HostAndPort)}");

// The cache is always available. Start the development administration UI only on explicit opt-in.
if (localDevelopment && bool.TryParse(builder.Configuration["DevelopmentTools:RedisInsight"], out bool enableRedisInsight) && enableRedisInsight)
{
    builder.AddContainer("redis-insight", "redis/redisinsight", "3.10.2")
        .WithDockerfile("../../../deploy/docker/maintenance", stage: "redis-insight")
        .WithHttpEndpoint(port: 5540, targetPort: 5540, name: "http")
        .WithEnvironment("RI_REDIS_HOST0", "redis")
        .WithEnvironment("RI_REDIS_PORT0", "6379")
        .WithEnvironment("RI_REDIS_ALIAS0", "ghaylai-cache")
        .WithEnvironment("RI_ACCEPT_TERMS_AND_CONDITIONS", "true")
        .WaitFor(redis);
}

// Object storage (RustFS, S3-compatible; replaces MinIO, whose images were withdrawn). CORS via RUSTFS_CORS_ALLOWED_ORIGINS so browser presigned PUTs from the admin (:5173)/dashboard (:5174) dev origins work without proxying through the API.
const string S3Bucket = "ghaylai-uploads";
const string AdminOrigin = "http://localhost:5173";
const string DashboardOrigin = "http://localhost:5174";

var s3User = builder.AddParameter("rustfs-user", "rustfsadmin");
var s3Password = builder.AddParameter("rustfs-password", "rustfsadmin", secret: true);

var rustfs = builder.AddContainer("rustfs", "rustfs/rustfs", "1.0.7")
    .WithDockerfile("../../../deploy/docker/maintenance", stage: "rustfs")
    .WithHttpEndpoint(targetPort: 9000, name: "api")
    .WithHttpEndpoint(targetPort: 9001, name: "console")
    .WithEnvironment("RUSTFS_ACCESS_KEY", s3User)
    .WithEnvironment("RUSTFS_SECRET_KEY", s3Password)
    .WithEnvironment("RUSTFS_CONSOLE_ENABLE", "true")
    .WithEnvironment("RUSTFS_CORS_ALLOWED_ORIGINS", $"{AdminOrigin},{DashboardOrigin}")
    .WithVolume($"{appPrefix}-rustfs-data", "/data")
    .WithLifetime(lifetime);

// Init container: bucket bootstrap (create + anonymous GetObject on public/* only — visibility lives in the key, so private/* and
// pre-#1410 tenants/* keys stay presigned-only; the API moves legacy public files under public/ on start). Script normalized to LF so /bin/sh in aws-cli doesn't choke on Windows CRLF.
var s3InitScript = ($$"""
until aws --endpoint-url http://rustfs:9000 s3api list-buckets > /dev/null 2>&1; do
  echo "waiting for rustfs...";
  sleep 2;
done;
aws --endpoint-url http://rustfs:9000 s3api head-bucket --bucket {{S3Bucket}} 2>/dev/null || aws --endpoint-url http://rustfs:9000 s3api create-bucket --bucket {{S3Bucket}};
aws --endpoint-url http://rustfs:9000 s3api put-bucket-policy --bucket {{S3Bucket}} --policy '{"Version":"2012-10-17","Statement":[{"Effect":"Allow","Principal":{"AWS":["*"]},"Action":["s3:GetObject"],"Resource":["arn:aws:s3:::{{S3Bucket}}/public/*"]}]}';
""").ReplaceLineEndings("\n");

var s3Init = builder.AddContainer("rustfs-init", "amazon/aws-cli", "2.43.2")
    .WithDockerfile("../../../deploy/docker/maintenance", stage: "aws-cli")
    .WithEntrypoint("/bin/sh")
    .WithArgs("-c", s3InitScript)
    .WithEnvironment("AWS_ACCESS_KEY_ID", s3User)
    .WithEnvironment("AWS_SECRET_ACCESS_KEY", s3Password)
    .WithEnvironment("AWS_DEFAULT_REGION", "us-east-1")
    .WaitFor(rustfs);

var s3ApiEndpoint = rustfs.GetEndpoint("api");

// DB migrator: applies pending migrations + seeds the root admin (admin@root.com), then exits; the API waits for its completion so it never starts against an unmigrated DB. Seed password is a dev-only default.
var migrator = builder.AddDotnetProject($"{appPrefix}-db-migrator", "../GhaylAI.DbMigrator/GhaylAI.DbMigrator.csproj")
    .WithReference(postgres)
    .WaitFor(postgres)
    .WithEnvironment("DatabaseOptions__Provider", "POSTGRESQL")
    .WithEnvironment("DatabaseOptions__ConnectionString", postgres.Resource.ConnectionStringExpression)
    .WithEnvironment("DatabaseOptions__MigrationsAssembly", "GhaylAI.Migrations.PostgreSQL")
    .WithEnvironment("Seed__DefaultAdminPassword", "123Pa$$word!")
    .WithArgs("apply", "--seed");

// Demo seeder (dev-only): provisions the acme/globex tenants + demo-login users via seed-demo. DOTNET_ENVIRONMENT=Development is required (console host ignores ASPNETCORE_ENVIRONMENT) or seed-demo refuses to run.
var demoSeeder = builder.AddDotnetProject($"{appPrefix}-demo-seeder", "../GhaylAI.DbMigrator/GhaylAI.DbMigrator.csproj")
    .WithReference(postgres)
    .WaitFor(postgres)
    .WaitForCompletion(migrator)
    .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
    .WithEnvironment("DatabaseOptions__Provider", "POSTGRESQL")
    .WithEnvironment("DatabaseOptions__ConnectionString", postgres.Resource.ConnectionStringExpression)
    .WithEnvironment("DatabaseOptions__MigrationsAssembly", "GhaylAI.Migrations.PostgreSQL")
    .WithEnvironment("Seed__DemoPassword", "Password123!")
    .WithArgs("seed-demo");

// API Service
var api = builder.AddDotnetProject($"{appPrefix}-api", "../GhaylAI.Api/GhaylAI.Api.csproj")
    .WithReference(postgres)
    .WaitFor(postgres)
    .WaitFor(redis)
    .WaitForCompletion(s3Init)
    .WaitForCompletion(migrator)
    .WaitForCompletion(demoSeeder)
    .WithExternalHttpEndpoints()
    .WithEnvironment("DatabaseOptions__Provider", "POSTGRESQL")
    .WithEnvironment("DatabaseOptions__ConnectionString", apiPgConnection)
    .WithEnvironment("DatabaseOptions__MigrationsAssembly", "GhaylAI.Migrations.PostgreSQL")
    .WithEnvironment("CachingOptions__Redis", redisConnectionString)
    .WithEnvironment("CachingOptions__EnableSsl", "false")
    // Hangfire dashboard (/jobs) creds — [Required], Password [MinLength(12)], ValidateOnStart; API won't boot without them. Dev-only, mirrors appsettings.Development.json.
    .WithEnvironment("HangfireOptions__UserName", "admin")
    .WithEnvironment("HangfireOptions__Password", "Password123!")
    .WithEnvironment("Storage__Provider", "s3")
    .WithEnvironment("Storage__S3__Bucket", S3Bucket)
    .WithEnvironment("Storage__S3__Region", "us-east-1")
    .WithEnvironment("Storage__S3__ServiceUrl", s3ApiEndpoint)
    .WithEnvironment("Storage__S3__AccessKey", s3User)
    .WithEnvironment("Storage__S3__SecretKey", s3Password)
    .WithEnvironment("Storage__S3__ForcePathStyle", "true")
    .WithEnvironment("Storage__S3__PublicBaseUrl", ReferenceExpression.Create($"{s3ApiEndpoint}/{S3Bucket}"));

if (localDevelopment)
{
    var mail = builder.AddContainer("mailpit", "axllent/mailpit", "v1.34.1")
        .WithEndpoint(targetPort: 1025, scheme: "tcp", name: "smtp")
        .WithHttpEndpoint(targetPort: 8025, name: "inbox");
    var smtp = mail.GetEndpoint("smtp");
    api.WaitFor(mail)
        .WithEnvironment("MailOptions__UseSendGrid", "false")
        .WithEnvironment("MailOptions__From", "noreply@example.com")
        .WithEnvironment("MailOptions__Smtp__Host", smtp.Property(EndpointProperty.Host))
        .WithEnvironment("MailOptions__Smtp__Port", smtp.Property(EndpointProperty.Port));
}

// Admin console (React + Vite). Target the API's HTTPS endpoint directly — UseHttpsRedirection's 307 to https is cross-origin and strips the Authorization header.
builder.AddJavaScriptApp($"{appPrefix}-admin", "../../../clients/admin", "dev")
    .WithNpm()
    .WithReference(api)
    .WaitFor(api)
    .WithHttpEndpoint(port: 5173, targetPort: 5173, isProxied: false)
    .WithExternalHttpEndpoints()
    .WithEnvironment("VITE_API_BASE_URL", api.GetEndpoint("https"));

// Tenant-facing dashboard (React + Vite, with SSE live feed)
builder.AddJavaScriptApp($"{appPrefix}-dashboard", "../../../clients/dashboard", "dev")
    .WithNpm()
    .WithReference(api)
    .WaitFor(api)
    .WithHttpEndpoint(port: 5174, targetPort: 5174, isProxied: false)
    .WithExternalHttpEndpoints()
    .WithEnvironment("VITE_API_BASE_URL", api.GetEndpoint("https"));

if (builder.ExecutionContext.IsRunMode)
{
    EnsureVolumesExist(
        Environment.GetEnvironmentVariable("ASPIRE_CONTAINER_RUNTIME") ?? "docker",
        $"{appPrefix}-postgres18-alpine-data",
        $"{appPrefix}-redis-data",
        $"{appPrefix}-rustfs-data");
}

await builder.Build().RunAsync();

// Workaround for https://github.com/microsoft/aspire/issues/21664: Aspire's orchestrator (DCP) checks for a
// named volume with `volume inspect` and only creates it when the error says "no such volume". Newer Docker
// (29.5+) words it "volume ... not found", so on a machine where the volumes don't exist yet DCP retries
// forever and no container ever starts. Creating them up front sidesteps that: `volume create` is a no-op
// for an existing volume, and any failure here is ignored (Aspire reports a missing runtime itself).
// Remove once an Aspire release ships the DCP fix.
static void EnsureVolumesExist(string containerRuntime, params string[] volumes)
{
    foreach (string volume in volumes)
    {
        try
        {
            using var process = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(containerRuntime, ["volume", "create", volume])
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                });
            if (process is not null && !process.WaitForExit(TimeSpan.FromSeconds(15)))
            {
                process.Kill();
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return;
        }
    }
}
