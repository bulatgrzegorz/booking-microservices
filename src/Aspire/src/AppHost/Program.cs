using System.Net.Sockets;
using System.Runtime.InteropServices;
using Aspire.Hosting.Dotnet;
using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

builder.AddDockerComposeEnvironment("docker-compose");

// 1. Database Services
var pgUsername = builder.AddParameter("pg-username", "postgres", secret: true);
var pgPassword = builder.AddParameter("pg-password", "postgres", secret: true);

var postgres = builder.AddPostgres("postgres", pgUsername, pgPassword)
    .WithImage("postgres:17")
    .WithEndpoint(
        "tcp",
        e =>
        {
            e.Port = 5432;
            e.TargetPort = 5432;
            e.IsProxied = true;
            e.IsExternal = false;
        })
    .WithArgs(
        "-c",
        "wal_level=logical",
        "-c",
        "max_prepared_transactions=10");

if (builder.ExecutionContext.IsPublishMode)
{
    postgres.WithDataVolume("postgres-data")
        .WithLifetime(ContainerLifetime.Persistent);
}


var flightDb = postgres.AddDatabase("flight");
var passengerDb = postgres.AddDatabase("passenger");
var identityDb = postgres.AddDatabase("identity");
var persistMessageDb = postgres.AddDatabase("wolverine");

var mongoUsername = builder.AddParameter("mongo-username", "root", secret: true);
var mongoPassword = builder.AddParameter("mongo-password", "secret", secret: true);

var mongo = builder.AddMongoDB("mongo", userName: mongoUsername, password: mongoPassword)
    .WithImage("mongo:8.0")
    .WithEndpoint(
        "tcp",
        e =>
        {
            e.Port = 27017;
            e.TargetPort = 27017;
            e.IsProxied = true;
            e.IsExternal = false;
        });

if (builder.ExecutionContext.IsPublishMode)
{
    mongo.WithDataVolume("mongo-data")
        .WithLifetime(ContainerLifetime.Persistent);
}


var redis = builder.AddRedis("redis")
    .WithImage("redis:7.4")
    .WithEndpoint(
        "tcp",
        e =>
        {
            e.Port = 6379;
            e.TargetPort = 6379;
            e.IsProxied = true;
            e.IsExternal = false;
        });

if (builder.ExecutionContext.IsPublishMode)
{
    redis.WithDataVolume("redis-data")
        .WithLifetime(ContainerLifetime.Persistent);
}


// KurrentDB is EventStoreDB's new name; this integration keeps the compose image. Its connection string is kurrentdb://,
// which Booking's EventStore 23.x client can't parse, so Booking gets an esdb:// one in Wire.
var eventstore = builder.AddKurrentDB("eventstore")
    // The bookworm-slim images are amd64 only, and EventStoreDB never gets ready under emulation on Apple silicon.
    .WithImageRegistry("docker.io")
    .WithImage("eventstore/eventstore", RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "24.10.5-alpha-arm64v8" : "24.10.5-bookworm-slim")
    .WithEnvironment("EVENTSTORE_CLUSTER_SIZE", "1")
    .WithEnvironment("EVENTSTORE_RUN_PROJECTIONS", "All")
    .WithEnvironment("EVENTSTORE_START_STANDARD_PROJECTIONS", "True")
    .WithEnvironment("EVENTSTORE_INSECURE", "True")
    .WithEnvironment("EVENTSTORE_ENABLE_ATOM_PUB_OVER_HTTP", "True")
    .WithEndpoint(
        "http",
        e =>
        {
            e.TargetPort = 2113;
            e.Port = 2113;
            e.IsProxied = true;
            e.IsExternal = true;
        })
    .WithEndpoint(
        port: 1113,
        targetPort: 1113,
        name: "tcp",
        isProxied: true,
        isExternal: false);

if (builder.ExecutionContext.IsPublishMode)
{
    eventstore.WithDataVolume("eventstore-data")
        .WithLifetime(ContainerLifetime.Persistent);
}

// 2. Messaging Services
var rabbitmqUsername = builder.AddParameter("rabbitmq-username", "guest", secret: true);
var rabbitmqPassword = builder.AddParameter("rabbitmq-password", "guest", secret: true);

var rabbitmq = builder.AddRabbitMQ("rabbitmq", rabbitmqUsername, rabbitmqPassword)
    .WithManagementPlugin()
    .WithImage("rabbitmq:4.3.6-management")
    .WithEndpoint(
        "tcp",
        e =>
        {
            e.TargetPort = 5672;
            e.Port = 5672;
            e.IsProxied = true;
            e.IsExternal = false;
        })
    .WithEndpoint(
        "management",
        e =>
        {
            e.TargetPort = 15672;
            e.Port = 15672;
            e.IsProxied = true;
            e.IsExternal = true;
        });

if (builder.ExecutionContext.IsPublishMode)
{
    rabbitmq.WithLifetime(ContainerLifetime.Persistent);
}

// // 3. Observability Services
var jaeger = builder.AddContainer("jaeger-all-in-one", "jaegertracing/all-in-one")
    .WithEndpoint(
        port: 6831,
        targetPort: 6831,
        name: "agent",
        protocol: ProtocolType.Udp,
        isProxied: true,
        isExternal: false)
    .WithEndpoint(port: 16686, targetPort: 16686, name: "http", isProxied: true, isExternal: true)
    .WithEndpoint(port: 14268, targetPort: 14268, name: "collector", isProxied: true, isExternal: false)
    .WithEndpoint(port: 14317, targetPort: 4317, name: "otlp-grpc", isProxied: true, isExternal: false)
    .WithEndpoint(port: 14318, targetPort: 4318, name: "otlp-http", isProxied: true, isExternal: false);

if (builder.ExecutionContext.IsPublishMode)
{
    jaeger.WithLifetime(ContainerLifetime.Persistent);
}

var zipkin = builder.AddContainer("zipkin-all-in-one", "openzipkin/zipkin:3.6.1")
    .WithEndpoint(port: 9411, targetPort: 9411, name: "http", isProxied: true, isExternal: true);

if (builder.ExecutionContext.IsPublishMode)
{
    zipkin.WithLifetime(ContainerLifetime.Persistent);
}

var otelCollector = builder.AddContainer("otel-collector", "otel/opentelemetry-collector-contrib:0.116.1")
    .WithBindMount(
        "../../../../deployments/configs/otel-collector-config.yaml",
        "/etc/otelcol-contrib/config.yaml",
        isReadOnly: true)
    .WithArgs("--config=/etc/otelcol-contrib/config.yaml")
    .WithEndpoint(port: 11888, targetPort: 1888, name: "otel-pprof", isProxied: true, isExternal: true)
    .WithEndpoint(port: 8888, targetPort: 8888, name: "otel-metrics", isProxied: true, isExternal: true)
    .WithEndpoint(port: 8889, targetPort: 8889, name: "otel-exporter-metrics", isProxied: true, isExternal: true)
    .WithEndpoint(port: 13133, targetPort: 13133, name: "otel-health", isProxied: true, isExternal: true)
    .WithEndpoint(port: 4317, targetPort: 4317, name: "otel-grpc", isProxied: true, isExternal: true)
    .WithEndpoint(port: 4318, targetPort: 4318, name: "otel-http", isProxied: true, isExternal: true)
    .WithEndpoint(port: 55679, targetPort: 55679, name: "otel-zpages", isProxied: true, isExternal: true);

if (builder.ExecutionContext.IsPublishMode)
{
    otelCollector.WithLifetime(ContainerLifetime.Persistent);
}

var prometheus = builder.AddContainer("prometheus", "prom/prometheus:v3.1.0")
    .WithBindMount("../../../../deployments/configs/prometheus.yaml", "/etc/prometheus/prometheus.yml")
    .WithArgs(
        "--config.file=/etc/prometheus/prometheus.yml",
        "--storage.tsdb.path=/prometheus",
        "--web.console.libraries=/usr/share/prometheus/console_libraries",
        "--web.console.templates=/usr/share/prometheus/consoles",
        "--web.enable-remote-write-receiver")
    .WithEndpoint(port: 9090, targetPort: 9090, name: "http", isProxied: true, isExternal: true);

if (builder.ExecutionContext.IsPublishMode)
{
    prometheus.WithLifetime(ContainerLifetime.Persistent);
}

var grafana = builder.AddContainer("grafana", "grafana/grafana:11.4.0")
    .WithEnvironment("GF_INSTALL_PLUGINS", "grafana-clock-panel,grafana-simple-json-datasource")
    .WithEnvironment("GF_SECURITY_ADMIN_USER", "admin")
    .WithEnvironment("GF_SECURITY_ADMIN_PASSWORD", "admin")
    .WithEnvironment("GF_FEATURE_TOGGLES_ENABLE", "traceqlEditor")
    .WithBindMount("../../../../deployments/configs/grafana/provisioning", "/etc/grafana/provisioning")
    .WithBindMount("../../../../deployments/configs/grafana/dashboards", "/var/lib/grafana/dashboards")
    .WithEndpoint(port: 3000, targetPort: 3000, name: "http", isProxied: true, isExternal: true);

if (builder.ExecutionContext.IsPublishMode)
{
    grafana.WithLifetime(ContainerLifetime.Persistent);
}

var nodeExporter = builder.AddContainer("node-exporter", "prom/node-exporter:v1.12.1")
    .WithBindMount("/proc", "/host/proc", isReadOnly: true)
    .WithBindMount("/sys", "/host/sys", isReadOnly: true)
    .WithBindMount("/", "/rootfs", isReadOnly: true)
    .WithArgs(
        "--path.procfs=/host/proc",
        "--path.rootfs=/rootfs",
        "--path.sysfs=/host/sys")
    .WithEndpoint(port: 9101, targetPort: 9100, name: "http", isProxied: true, isExternal: true);

if (builder.ExecutionContext.IsPublishMode)
{
    nodeExporter.WithLifetime(ContainerLifetime.Persistent);
}

var tempo = builder.AddContainer("tempo", "grafana/tempo:2.7.0")
    .WithBindMount("../../../../deployments/configs/tempo.yaml", "/etc/tempo.yaml", isReadOnly: true)
    .WithArgs("--config.file=/etc/tempo.yaml")
    .WithEndpoint(port: 3200, targetPort: 3200, name: "http", isProxied: true, isExternal: false)
    .WithEndpoint(port: 9095, targetPort: 9095, name: "grpc", isProxied: true, isExternal: false)
    .WithEndpoint(port: 4317, targetPort: 4317, name: "otlp-grpc", isProxied: true, isExternal: false)
    .WithEndpoint(port: 4318, targetPort: 4318, name: "otlp-http", isProxied: true, isExternal: false);

if (builder.ExecutionContext.IsPublishMode)
{
    tempo.WithLifetime(ContainerLifetime.Persistent);
}

var loki = builder.AddContainer("loki", "grafana/loki:3.3.2")
    .WithBindMount("../../../../deployments/configs/loki-config.yaml", "/etc/loki/local-config.yaml", isReadOnly: true)
    .WithArgs("-config.file=/etc/loki/local-config.yaml")
    .WithEndpoint(port: 3100, targetPort: 3100, name: "http", isProxied: true, isExternal: false)
    .WithEndpoint(port: 9096, targetPort: 9096, name: "grpc", isProxied: true, isExternal: false);

if (builder.ExecutionContext.IsPublishMode)
{
    loki.WithLifetime(ContainerLifetime.Persistent);
}

var elasticsearch = builder.AddElasticsearch("elasticsearch")
    .WithImage("docker.elastic.co/elasticsearch/elasticsearch:8.17.0")
    .WithEnvironment("discovery.type", "single-node")
    .WithEnvironment("cluster.name", "docker-cluster")
    .WithEnvironment("node.name", "docker-node")
    .WithEnvironment("ES_JAVA_OPTS", "-Xms512m -Xmx512m")
    .WithEnvironment("xpack.security.enabled", "false")
    .WithEnvironment("xpack.security.http.ssl.enabled", "false")
    .WithEnvironment("xpack.security.transport.ssl.enabled", "false")
    .WithEnvironment("network.host", "0.0.0.0")
    .WithEnvironment("http.port", "9200")
    .WithEnvironment("transport.host", "localhost")
    .WithEnvironment("bootstrap.memory_lock", "true")
    .WithEnvironment("cluster.routing.allocation.disk.threshold_enabled", "false")
    .WithEndpoint(
        "http",
        e =>
        {
            e.TargetPort = 9200;
            e.Port = 9200;
            e.IsProxied = true;
            e.IsExternal = false;
        })
    .WithEndpoint(
        "internal",
        e =>
        {
            e.TargetPort = 9300;
            e.Port = 9300;
            e.IsProxied = true;
            e.IsExternal = false;
        })
    .WithDataVolume("elastic-data");

if (builder.ExecutionContext.IsPublishMode)
{
    elasticsearch.WithLifetime(ContainerLifetime.Persistent);
}

var kibana = builder.AddContainer("kibana", "docker.elastic.co/kibana/kibana:8.17.0")
    .WithEnvironment("ELASTICSEARCH_HOSTS", "http://elasticsearch:9200")
    .WithEndpoint(port: 5601, targetPort: 5601, name: "http", isProxied: true, isExternal: true)
    .WithReference(elasticsearch)
    .WaitFor(elasticsearch);

if (builder.ExecutionContext.IsPublishMode)
{
    kibana.WithLifetime(ContainerLifetime.Persistent);
}


// 5. Application Services
// Opt-in, docker-compose style: `aspire run -- --ApiContainer true` runs every service of this repo from its image instead
// of as a local process. The functional tests turn it on for their Container mode, and re-host Booking for InProcess.
IResourceBuilder<ExecutableResource>? lastPublish = null;
var containers = builder.Configuration.GetValue<bool>("ApiContainer");

// Every service gets its peers' addresses from their Aspire endpoints, not from the fixed localhost ports in its
// appsettings: the functional tests give every project a random port.
var identity = Service(
    "identity-service",
    "Identity",
    6005,
    service => service
        .WithReference(identityDb)
        // Identity validates its own tokens too (register-user), against its own address.
        .WithEnvironment("Jwt__Authority", new EndpointReference((IResourceWithEndpoints)service.Resource, "http")),
    identityDb);

// Identity issues the tokens; every service that validates them fetches its signing keys here. The issuer stays the fixed
// AuthOptions:IssuerUri, so a token reads the same from every address.
var identityUrl = identity.GetEndpoint("http");

var passenger = Service(
    "passenger-service",
    "Passenger",
    6012,
    service => service.WithReference(passengerDb).WithEnvironment("Jwt__Authority", identityUrl),
    passengerDb,
    identity);

var flight = Service(
    "flight-service",
    "Flight",
    5004,
    service => service.WithReference(flightDb).WithEnvironment("Jwt__Authority", identityUrl),
    flightDb,
    identity);

// Booking, where the journeys start: it calls Flight and Passenger over gRPC and keeps bookings in EventStoreDB.
Service(
    "booking-service",
    "Booking",
    6010,
    service => service
        // KurrentDB's connection string is kurrentdb://, which Booking's EventStore 23.x client can't parse.
        .WithEnvironment(
            "EventStoreOptions__ConnectionString",
            ReferenceExpression.Create($"esdb://{eventstore.Resource.PrimaryEndpoint.Property(EndpointProperty.HostAndPort)}?tls=false"))
        .WithEnvironment("Jwt__Authority", identityUrl)
        .WithEnvironment("Grpc__FlightAddress", Grpc(flight))
        .WithEnvironment("Grpc__PassengerAddress", Grpc(passenger)),
    eventstore,
    identity,
    flight,
    passenger);

builder.AddDotnetProject("api-gateway", "../../../ApiGateway/src/ApiGateway.csproj");

builder.Build().Run();

return;

// A service of this repo, as a project or (ApiContainer) as a container, with what every service connects to (its
// Wolverine store, Mongo read models, RabbitMQ), its own wiring, and a wait for everything it uses.
IResourceBuilder<IResourceWithEndpoints> Service(
    string name,
    string service,
    int httpPort,
    Action<IResourceBuilder<IResourceWithEnvironment>> wire,
    params IResourceBuilder<IResource>[] dependencies)
{
    if (containers)
    {
        var container = ServiceContainer(name, service, httpPort);
        wire(container);
        return Common(container, name, dependencies);
    }

    var project = builder.AddDotnetProject(name, $"../../../Services/{service}/src/{service}.Api/{service}.Api.csproj");
    wire(project);
    return Common(project, name, dependencies);
}

IResourceBuilder<T> Common<T>(IResourceBuilder<T> service, string name, IResourceBuilder<IResource>[] dependencies)
    where T : class, IResourceWithEnvironment, IResourceWithEndpoints, IResourceWithWaitSupport
{
    service
        .WithReference(persistMessageDb)
        .WithReference(mongo)
        .WithReference(rabbitmq)
        // Griffin names the service in code (ObservabilityOptions:ServiceName); the resource name keeps traces and logs
        // on the right resource.
        .WithEnvironment("ObservabilityOptions__ServiceName", name)
        .WithHttpHealthCheck("/health");

    foreach (var dependency in dependencies.Concat([persistMessageDb, mongo, rabbitmq]))
    {
        service.WaitFor(dependency);
    }

    return service;
}

// A service as a container, from an image the .NET SDK builds on every run (named after its .Api project). CI ships the
// images from src/Services/<Service>/Dockerfile; the SDK publish skips their in-container restore and SDK image.
IResourceBuilder<ContainerResource> ServiceContainer(string name, string service, int httpPort)
{
    var publish = builder.AddExecutable(
        $"{name}-image",
        "dotnet",
        $"../../../Services/{service}/src/{service}.Api",
        "publish",
        "-t:PublishContainer",
        "-c",
        "Release",
        "-p:ContainerUser=root"); // as the Dockerfiles run it: Identity writes its signing keys under /app

    // One publish at a time: they all build the same BuildingBlocks projects.
    if (lastPublish is not null)
    {
        publish.WaitForCompletion(lastPublish);
    }

    lastPublish = publish;

    return builder.AddContainer(name, $"{service.ToLowerInvariant()}-api", "latest")
        .WaitForCompletion(publish)
        .WithHttpEndpoint(port: httpPort, targetPort: 8080, name: "http") // the launchSettings port, so the gateway finds it
        // gRPC between containers is plain HTTP/2 (h2c), which Kestrel serves only on a port that speaks nothing else.
        .WithHttpEndpoint(targetPort: 8081, name: "grpc")
        .WithEnvironment("Kestrel__Endpoints__Http__Url", "http://+:8080")
        .WithEnvironment("Kestrel__Endpoints__Grpc__Url", "http://+:8081")
        .WithEnvironment("Kestrel__Endpoints__Grpc__Protocols", "Http2")
        .WithOtlpExporter()
        // The environment the launch profiles give the projects: images default to Production, which maps no /health
        // (Griffin maps it in Development only).
        .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development");
}

// Where Booking reaches a peer over gRPC: a project's https endpoint (its http one also serves HTTP/1.1, so no h2c), or a
// container's HTTP/2-only port.
EndpointReference Grpc(IResourceBuilder<IResourceWithEndpoints> peer) => peer.GetEndpoint(containers ? "grpc" : "https");
