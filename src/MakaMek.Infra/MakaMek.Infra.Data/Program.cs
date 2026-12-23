using Pulumi;
using Pulumi.Cloudflare;
using Pulumi.Cloudflare.Inputs;
using Config = Pulumi.Config;

return await Deployment.RunAsync(() =>
{
    var config = new Config();

    // Account id comes from stack config (pulumi config set accountId ...)
    // or falls back to the CLOUDFLARE_ACCOUNT_ID env injected by the
    // data-infra workflow / local shell.
    var accountId = config.Get("accountId")
        ?? Environment.GetEnvironmentVariable("CLOUDFLARE_ACCOUNT_ID")
        ?? throw new InvalidOperationException(
            "accountId is required: run 'pulumi config set accountId <id>' or export CLOUDFLARE_ACCOUNT_ID.");
    var bucketName = config.Get("bucketName") ?? "makamek-data";
    // R2 bucket location hint: optional; valid values are
    // "apac", "enam", "wnam", "weur", "eeur". Unset lets Cloudflare pick.
    // Used only for the bucket Location below, NOT for the custom domain's
    // Jurisdiction input (which is a regulatory constraint, not a location).
    var locationHint = config.Get("locationHint");
    // Public custom domain under the makamek.nl zone that serves the bucket.
    var customDomain = config.Get("customDomain") ?? "data.makamek.nl";
    // Preview content (experimental packs that must not be part of the
    // redistributable data release) gets its own bucket and domain. The app
    // has no built-in reference to it; it is added manually as a Bucket
    // provider in Settings by whoever knows the URL.
    var previewBucketName = config.Get("previewBucketName") ?? "makamek-data-preview";
    var previewCustomDomain = config.Get("previewCustomDomain") ?? "data-preview.makamek.nl";
    // Large WASM release assets (the AOT-compiled dotnet.native.wasm exceeds
    // the 25 MiB Cloudflare Pages per-file upload limit) are served from their
    // own bucket through a custom domain and fetched cross-origin by the app.
    var wasmBucketName = config.Get("wasmBucketName") ?? "makamek-wasm";
    var wasmCustomDomain = config.Get("wasmCustomDomain") ?? "wasm.makamek.nl";
    // The DNS stack (MakaMek.Infra.Dns) owns the makamek.nl zone and exposes
    // its zoneId as a stack output. We reference it cross-stack so the R2
    // custom domain can be provisioned here without duplicating zone state.
    var dnsStackName = config.Require("dnsStack");
    var dnsStack = new StackReference("makamek-dns-stack", new StackReferenceArgs
    {
        Name = $"{Deployment.Instance.OrganizationName}/makamek-infra-dns/{dnsStackName}",
    });
    var zoneId = dnsStack.RequireOutput("zoneId").Apply(v => (string)v);

    // ------------------------------------------------------------------
    // R2 buckets: the production data bucket is a flat mirror of the
    // repository data/ folder at the last released tag, written only by the
    // deploy-data-release workflow. The preview bucket holds experimental
    // packs that are not redistributable; it is published manually from a
    // developer machine. The wasm bucket holds the oversized native WASM
    // module (dotnet.native.wasm) written by the deploy-wasm-release workflow.
    // All are read publicly via their custom domains.
    // ------------------------------------------------------------------
    var (bucket, r2CustomDomain) = CreatePublicBucket(
        "data-bucket",
        "data-custom-domain",
        "data-bucket-cors",
        bucketName,
        customDomain);

    var (previewBucket, previewR2CustomDomain) = CreatePublicBucket(
        "data-preview-bucket",
        "data-preview-custom-domain",
        "data-preview-bucket-cors",
        previewBucketName,
        previewCustomDomain);

    var (wasmBucket, wasmR2CustomDomain) = CreatePublicBucket(
        "wasm-bucket",
        "wasm-custom-domain",
        "wasm-bucket-cors",
        wasmBucketName,
        wasmCustomDomain);

    (R2Bucket Bucket, R2CustomDomain Domain) CreatePublicBucket(
        string bucketResourceName,
        string domainResourceName,
        string corsResourceName,
        string name,
        string domain)
    {
        var dataBucket = new R2Bucket(bucketResourceName, new R2BucketArgs
        {
            AccountId = accountId,
            Name = name,
            Location = locationHint!,
        });

        // The custom domain is created against a zone in the same Cloudflare
        // account (the Dns stack's zone). Cloudflare owns the resulting CNAME
        // record and TLS certificate for the hostname, so the Dns stack must
        // not define any conflicting record there.
        var dataDomain = new R2CustomDomain(domainResourceName, new R2CustomDomainArgs
        {
            AccountId = accountId,
            BucketName = dataBucket.Name,
            Domain = domain,
            Enabled = true,
            ZoneId = zoneId,
        });

        _ = new R2BucketCors(corsResourceName, new R2BucketCorsArgs
        {
            AccountId = accountId,
            BucketName = dataBucket.Name,
            Rules = new[]
            {
                new R2BucketCorsRuleArgs
                {
                    Id = "Public read-only asset fetches",
                    Allowed = new R2BucketCorsRuleAllowedArgs
                    {
                        Origins = new[] { "*" },
                        Methods = new[] { "GET", "HEAD" },
                        Headers = new[] { "*" },
                    },
                    MaxAgeSeconds = 7200,
                },
            },
        });

        return (dataBucket, dataDomain);
    }

    return new Dictionary<string, object?>
    {
        ["bucketName"] = bucket.Name,
        ["customDomain"] = r2CustomDomain.Domain,
        // Public base URL for the deploy-data-release workflow; set the repo
        // variable vars.DATA_BUCKET_BASE_URL to this value.
        ["baseUrl"] = Output.Format($"https://{r2CustomDomain.Domain}"),
        // Preview bucket: experimental packs, that
        // are not part of the redistributable data release. No app default
        // points here; add it manually in Settings as a Bucket provider.
        ["previewBucketName"] = previewBucket.Name,
        ["previewCustomDomain"] = previewR2CustomDomain.Domain,
        ["previewBaseUrl"] = Output.Format($"https://{previewR2CustomDomain.Domain}"),
        // Large WASM release assets bucket (dotnet.native.wasm): set the repo
        // variable vars.WASM_ASSETS_BASE_URL to wasmBaseUrl and create an R2
        // S3 token scoped to this bucket for the deploy-wasm-release workflow.
        ["wasmBucketName"] = wasmBucket.Name,
        ["wasmCustomDomain"] = wasmR2CustomDomain.Domain,
        ["wasmBaseUrl"] = Output.Format($"https://{wasmR2CustomDomain.Domain}"),
        // S3 API endpoint used by the release asset workflows and local
        // publishes (aws s3 sync --endpoint-url <s3Endpoint>).
        ["s3Endpoint"] = Output.Format($"https://{accountId}.r2.cloudflarestorage.com"),
        // After the first 'up': enable public access (dashboard -> bucket ->
        // Settings -> Public Access) and set the repo variable
        // vars.DATA_BUCKET_BASE_URL to the baseUrl output above. Then create an R2
        // API token (S3 credentials) for the CI upload and store it as the repo
        // secrets R2_ACCESS_KEY_ID / R2_SECRET_ACCESS_KEY alongside
        // CLOUDFLARE_R2_BUCKET. The Cloudflare API does not expose S3 token
        // creation, so this pairing is set up manually once.
    };
});
