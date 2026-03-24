#:sdk Aspire.AppHost.Sdk@13.2.0
#:package Aspire.Hosting.Azure.AppContainers@13.2.0
#:package Aspire.Hosting.Azure@13.2.0
#:package Aspire.Hosting.Azure.KeyVault@13.2.0
#:package Aspire.Hosting.Azure.Network@13.2.0

#pragma warning disable ASPIREAZURE003

using Azure.Provisioning;
using Azure.Provisioning.AppContainers;
using Azure.Provisioning.Expressions;
using Json.Patch;

const string APPNAME = "myemqx";

var builder = DistributedApplication.CreateBuilder(args);

var vnet = builder.AddAzureVirtualNetwork($"vnet-{APPNAME}", "10.0.0.0/16");
var containerAppsSubnet = vnet.AddSubnet("container-apps", "10.0.0.0/24");
var privateEndpointsSubnet = vnet.AddSubnet("private-endpoints", "10.0.2.0/24");


builder.AddAzureContainerAppEnvironment($"cae-{APPNAME}")
    .WithDelegatedSubnet(containerAppsSubnet);

var keyVault = builder.AddAzureKeyVault($"kv-{APPNAME}");

var sslCertParameter = builder.AddParameter("sslCert", "SSL certificate value");
var sslKeyParameter = builder.AddParameter("sslKey", "SSL key value");

var s1 = keyVault.AddSecret("ssl-cert", sslCertParameter);
var s2 = keyVault.AddSecret("ssl-key", sslKeyParameter);

var etcd = builder.AddDockerfile("etcd", "etcd")
    .WithEndpoint(targetPort: 2379, name: "client")
    .WithEndpoint(targetPort: 2380, name: "peer")
    .WithEnvironment("ALLOW_NONE_AUTHENTICATION", "yes")
    .PublishAsAzureContainerApp((infra, app) => { });

builder.AddDockerfile("emqx", ".")
    .WithEndpoint(port: 1883, targetPort: 1883, name: "port1883")
    .WithEndpoint(port: 8083, targetPort: 8083, name: "port8083")
    .WithEndpoint(port: 8084, targetPort: 8084, name: "port8084")
    .WithEndpoint(port: 8883, targetPort: 8883, name: "port8883")
    .WithEndpoint(port: 18083, targetPort: 18083, name: "port18083")
    .WithEnvironment("EMQX_CLUSTER__DISCOVERY_STRATEGY", "etcd")
    .WithEnvironment("EMQX_CLUSTER__ETCD__SERVER", etcd.Resource.Name)
    .WithReference(keyVault)
    .WithEnvironment("EMQX_LISTENERS__SSL__DEFAULT__SSL_OPTIONS__CERTFILE", "/mnt/certs/ssl-cert")
    .WithEnvironment("EMQX_LISTENERS__SSL__DEFAULT__SSL_OPTIONS__KEYFILE", "/mnt/certs/ssl-key")
    //.WithEnvironment("EMQX_LISTENERS__SSL__DEFAULT__SSL_OPTIONS__CACERTFILE", "/mnt/certs/ssl-cacert")
    .PublishAsAzureContainerApp((infra, app) =>
    {
        var vaultUriParam = infra.GetProvisionableResources()
            .OfType<ProvisioningParameter>()
            .First(p => p.BicepIdentifier.EndsWith("_outputs_vaulturi"));

        var identityIdParam = infra.GetProvisionableResources()
            .OfType<ProvisioningParameter>()
            .First(p => p.BicepIdentifier.Contains("identity") &&
                        p.BicepIdentifier.EndsWith("_outputs_id"));

        app.Configuration.Secrets.Add(new ContainerAppWritableSecret
        {
            Name = "ssl-cert",
            KeyVaultUri = new BicepValue<Uri>((BicepExpression) BicepFunction.Interpolate($"{vaultUriParam}secrets/ssl-cert")!),
            Identity = BicepFunction.Interpolate($"{identityIdParam}")
        });
        app.Configuration.Secrets.Add(new ContainerAppWritableSecret
        {
            Name = "ssl-key",
            KeyVaultUri = new BicepValue<Uri>((BicepExpression) BicepFunction.Interpolate($"{vaultUriParam}secrets/ssl-key")!),
            Identity = BicepFunction.Interpolate($"{identityIdParam}")
        });
        /*
        app.Configuration.Secrets.Add(new ContainerAppWritableSecret
        {
            Name = "ssl-cacert",
            KeyVaultUrl = BicepFunction.Interpolate($"{kvUri}secrets/ssl-cacert"),
            Identity = "system"
        });
        */

        app.Template.Volumes.Add(new ContainerAppVolume
        {
            Name = "ssl-certs",
            StorageType = ContainerAppStorageType.Secret
        });
        app.Template.Containers[0].Value!.VolumeMounts.Add(new ContainerAppVolumeMount
        {
            VolumeName = "ssl-certs",
            MountPath = "/mnt/certs"
        });

        var ingress = app.Configuration.Ingress;
        var ports = ingress.AdditionalPortMappings.Select(m => m.Value!.TargetPort.Value!).ToList();
        
        ingress.AdditionalPortMappings.Clear();
        ingress.External = true;
        foreach (var port in ports)
        {
            ingress.AdditionalPortMappings.Add(new IngressPortMapping
            {
                TargetPort = port,
                External = true
            });
        }
    });

builder.Build().Run();
