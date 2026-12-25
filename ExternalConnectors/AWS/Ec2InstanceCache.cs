// SPDX-License-Identifier: GPL-2.0-or-later
using System.Collections.Concurrent;

namespace ExternalConnectors.AWS;

/// <summary>Keeps the instances of each access key and region for a minute, so that opening a folder asks AWS once.</summary>
/// <param name="createClient">Makes the client for an access key ID, its secret and a region.</param>
internal sealed class Ec2InstanceCache(Func<string, string, string, Ec2Client> createClient, TimeProvider? clock = null)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<(string KeyId, string Region), (DateTimeOffset Time, List<InstanceInfo> Instances)> _answers = new();

    internal async Task<List<InstanceInfo>> GetAsync(string keyId, string secret, string region)
    {
        if (_answers.TryGetValue((keyId, region), out var answer) && _clock.GetUtcNow() - answer.Time < Lifetime)
            return answer.Instances;

        using Ec2Client client = createClient(keyId, secret, region);
        List<InstanceInfo> instances = await client.DescribeInstancesAsync().ConfigureAwait(false);
        _answers[(keyId, region)] = (_clock.GetUtcNow(), instances);
        return instances;
    }
}
