using Microsoft.Extensions.Configuration;
using Microsoft.Kiota.Abstractions;
using System;
using Soenneker.DNSimple.Domains.Abstract;
using Soenneker.DNSimple.OpenApiClient;
using Soenneker.DNSimple.OpenApiClient.Item;
using Soenneker.DNSimple.OpenApiClient.Item.Domains;
using Soenneker.DNSimple.OpenApiClient.Item.Domains.Item;
using Soenneker.DNSimple.OpenApiClient.Models;
using Soenneker.DNSimple.OpenApiClientUtil.Abstract;
using Soenneker.Extensions.Configuration;
using Soenneker.Extensions.String;
using Soenneker.Extensions.Task;
using Soenneker.Extensions.ValueTask;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Soenneker.DNSimple.Domains;

/// <inheritdoc cref="IDNSimpleDomainsUtil"/>
public sealed class DNSimpleDomainsUtil : IDNSimpleDomainsUtil
{
    private readonly IDNSimpleOpenApiClientUtil _clientUtil;
    private readonly int _accountId;
    private volatile Tuple<DNSimpleOpenApiClient, WithAccountItemRequestBuilder>? _account;

    public DNSimpleDomainsUtil(IDNSimpleOpenApiClientUtil clientUtil, IConfiguration configuration)
    {
        _clientUtil = clientUtil;
        string accountId = configuration.GetStringStrict("DNSimple:AccountId");
        _accountId = int.TryParse(accountId, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int id)
            ? id
            : (int)new System.ComponentModel.Int32Converter().ConvertFromInvariantString(accountId)!;
    }

    public async ValueTask<IEnumerable<Domain>> List(string? nameLike = null, int? registrantId = null, string? sort = null,
        CancellationToken cancellationToken = default)
    {
        DNSimpleOpenApiClient client = await _clientUtil.Get(cancellationToken).NoSync();

        var domains = GetAccount(client).Domains;
        if (!nameLike.HasContent() && registrantId is null && !sort.HasContent())
        {
            var all = await domains.GetAsync(cancellationToken: cancellationToken).NoSync();
            return all?.Data is { } items ? items : [];
        }

        ListDomains200Response? response = await domains.GetAsync(Configure(nameLike, registrantId, sort), cancellationToken).NoSync();
        return response?.Data is { } data ? data : [];
    }

    private static Action<RequestConfiguration<DomainsRequestBuilder.DomainsRequestBuilderGetQueryParameters>>
        Configure(string? nameLike, int? registrantId, string? sort) => config =>
    {
        var queryParams = config.QueryParameters;
        if (nameLike.HasContent())
            queryParams.NameLike = nameLike;

        if (registrantId.HasValue)
            queryParams.RegistrantId = registrantId.Value;

        if (sort.HasContent())
        {
            queryParams.Sort = sort switch
            {
                "id:asc" => SortDomains.IdColonAsc,
                "id:desc" => SortDomains.IdColonDesc,
                "name:asc" => SortDomains.NameColonAsc,
                "name:desc" => SortDomains.NameColonDesc,
                "expiration:asc" => SortDomains.ExpirationColonAsc,
                "expiration:desc" => SortDomains.ExpirationColonDesc,
                _ => null
            };
        }
    };

    public async ValueTask<Domain?> Get(string domainNameOrId, CancellationToken cancellationToken = default)
    {
        DNSimpleOpenApiClient client = await _clientUtil.Get(cancellationToken).NoSync();

        GetDomain200Response? response =
            await GetAccount(client).Domains[domainNameOrId].GetAsync(cancellationToken: cancellationToken).NoSync();
        return response?.Data;
    }

    public async ValueTask<Domain?> Create(string domainName, CancellationToken cancellationToken = default)
    {
        DNSimpleOpenApiClient client = await _clientUtil.Get(cancellationToken).NoSync();

        var body = new DomainCreateRequest
        {
            Name = domainName
        };

        CreateDomain201Response? response = await GetAccount(client).Domains.PostAsync(body, cancellationToken: cancellationToken).NoSync();
        return response?.Data;
    }

    public async ValueTask Delete(string domainNameOrId, CancellationToken cancellationToken = default)
    {
        DNSimpleOpenApiClient client = await _clientUtil.Get(cancellationToken).NoSync();

        await GetAccount(client).Domains[domainNameOrId].DeleteAsync(cancellationToken: cancellationToken).NoSync();
    }

    // Cache only the parent. Each request needs its own mutable path parameters.
    private WithAccountItemRequestBuilder GetAccount(DNSimpleOpenApiClient client)
    {
        var cached = _account;
        if (cached is not null && ReferenceEquals(cached.Item1, client))
            return cached.Item2;

        var builder = client[_accountId];
        _account = Tuple.Create(client, builder);
        return builder;
    }
}
