using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RustPlusDesk.Services.Cloud;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RustPlusDesktop.Tests;

/// <summary>
/// The app registers the cloud's alarm device with Facepunch only when the cloud could not,
/// and tells the platform which login it used without sending the login itself.
/// </summary>
[TestClass]
public class CloudDeviceRegistrarTests
{
    private static readonly CloudDeviceRegistrar.Pending Device = new("rustplusdesktop-cloud", "ExponentPushToken[cloud]");

    private sealed class Calls
    {
        public List<(string Token, CloudDeviceRegistrar.Pending Device)> Registered { get; } = new();
        public List<(string Hash, CloudDeviceRegistrar.Pending Device)> Confirmed { get; } = new();
    }

    private static Task<CloudDeviceRegistrar.Outcome> Run(
        Calls calls,
        CloudDeviceRegistrar.Pending? pending,
        string? token = "login",
        Exception? refusal = null,
        int confirmStatus = 200)
        => CloudDeviceRegistrar.RunAsync(
            fetchPending: () => Task.FromResult(pending),
            readLoginToken: () => token,
            register: (t, d, _) =>
            {
                if (refusal != null) throw refusal;
                calls.Registered.Add((t, d));
                return Task.CompletedTask;
            },
            confirm: (h, d) =>
            {
                calls.Confirmed.Add((h, d));
                return Task.FromResult(confirmStatus);
            },
            log: _ => { });

    [TestMethod]
    public async Task Does_nothing_when_the_cloud_registered_its_device_itself()
    {
        var calls = new Calls();

        var outcome = await Run(calls, pending: null);

        Assert.AreEqual(CloudDeviceRegistrar.Outcome.NothingPending, outcome);
        Assert.AreEqual(0, calls.Registered.Count);
        Assert.AreEqual(0, calls.Confirmed.Count);
    }

    [TestMethod]
    public async Task Registers_a_waiting_device_and_confirms_it_by_the_login_hash()
    {
        var calls = new Calls();

        var outcome = await Run(calls, Device);

        Assert.AreEqual(CloudDeviceRegistrar.Outcome.Registered, outcome);
        Assert.AreEqual(("login", Device), calls.Registered[0]);
        Assert.AreEqual(CloudDeviceRegistrar.TokenHash("login"), calls.Confirmed[0].Hash);
        Assert.AreEqual(Device, calls.Confirmed[0].Device);
    }

    [TestMethod]
    public async Task Waits_for_a_login_before_registering()
    {
        var calls = new Calls();

        var outcome = await Run(calls, Device, token: null);

        Assert.AreEqual(CloudDeviceRegistrar.Outcome.NoLogin, outcome);
        Assert.AreEqual(0, calls.Registered.Count);
    }

    [TestMethod]
    public async Task Does_not_confirm_a_registration_Facepunch_refused()
    {
        var calls = new Calls();

        var outcome = await Run(calls, Device, refusal: new System.Net.Http.HttpRequestException("400"));

        Assert.AreEqual(CloudDeviceRegistrar.Outcome.Refused, outcome);
        Assert.AreEqual(0, calls.Confirmed.Count);
    }

    [TestMethod]
    public async Task Reports_a_login_that_changed_meanwhile_as_stale()
    {
        var outcome = await Run(new Calls(), Device, confirmStatus: 409);

        Assert.AreEqual(CloudDeviceRegistrar.Outcome.Stale, outcome);
    }

    [TestMethod]
    public void Reads_the_waiting_device_from_the_platform_answer()
    {
        var parsed = CloudDeviceRegistrar.ParsePending(JObject.Parse(
            "{\"device_id\":\"rustplusdesktop-cloud\",\"push_token\":\"ExponentPushToken[cloud]\"}"));

        Assert.AreEqual(Device, parsed);
        Assert.IsNull(CloudDeviceRegistrar.ParsePending(null));
        Assert.IsNull(CloudDeviceRegistrar.ParsePending(JValue.CreateNull()));
        Assert.IsNull(CloudDeviceRegistrar.ParsePending(JObject.Parse("{\"device_id\":\"x\"}")));
    }

    [TestMethod]
    public async Task Renews_a_registered_device_because_Facepunch_drops_registrations_quietly()
    {
        var registered = new List<(string Token, CloudDeviceRegistrar.Pending Device)>();
        var log = new List<string>();
        Task Register(string t, CloudDeviceRegistrar.Pending d, CancellationToken _) { registered.Add((t, d)); return Task.CompletedTask; }

        var outcome = await CloudDeviceRegistrar.RenewCoreAsync(() => Task.FromResult<CloudDeviceRegistrar.Pending?>(Device), () => "login", Register, log.Add);

        Assert.AreEqual(CloudDeviceRegistrar.Outcome.Registered, outcome);
        Assert.AreEqual(("login", Device), registered[0]);
        StringAssert.Contains(log[0], "Renewed");

        // Nothing registered, or no login here: nothing to renew.
        Assert.AreEqual(CloudDeviceRegistrar.Outcome.NothingPending,
            await CloudDeviceRegistrar.RenewCoreAsync(() => Task.FromResult<CloudDeviceRegistrar.Pending?>(null), () => "login", Register, log.Add));
        Assert.AreEqual(CloudDeviceRegistrar.Outcome.NoLogin,
            await CloudDeviceRegistrar.RenewCoreAsync(() => Task.FromResult<CloudDeviceRegistrar.Pending?>(Device), () => null, Register, log.Add));
        Assert.AreEqual(1, registered.Count);

        Assert.AreEqual(CloudDeviceRegistrar.Outcome.Refused,
            await CloudDeviceRegistrar.RenewCoreAsync(() => Task.FromResult<CloudDeviceRegistrar.Pending?>(Device), () => "login",
                (_, _, _) => throw new InvalidOperationException("400"), log.Add));
    }

    [TestMethod]
    public void Hashes_the_login_the_way_the_platform_does()
    {
        // PHP: hash('sha256', 'abc')
        Assert.AreEqual("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", CloudDeviceRegistrar.TokenHash("abc"));
    }
}
