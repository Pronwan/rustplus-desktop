using RustPlusDesk.Services.Cloud;

namespace RustPlusDesk.Services
{
    /// <summary>
    /// Whether the app asks Rust+ for vending shops at all.
    ///
    /// Facepunch stopped sending vending-machine and dynamic event markers to Rust+ on most
    /// servers, and every shop request counts towards the app's request rate, which should stay
    /// close to Facepunch's own web app. So shop requests are off unless the backend's
    /// <c>rustplus_shops</c> feature flag turns them on. While off, the app hides the shops UI,
    /// skips the shop probe and the Deep Sea shop read, and takes events from the cloud.
    /// </summary>
    public static class RustApiFeatures
    {
        public const string ShopRequestsFlag = "rustplus_shops";

        /// <summary>
        /// True while shop requests are off. Fail-closed: an unreachable flag feed keeps them off.
        /// </summary>
        public static bool EventsAndShopsRemoved => !CloudFeatureFlags.IsWithinWindow(ShopRequestsFlag);
    }
}
