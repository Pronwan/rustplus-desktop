using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading.Tasks;

namespace RustPlusDesk.Services.Cloud
{
    /// <summary>
    /// The site notice the team sets in the dashboard, read from the public
    /// <c>/api/v1/site-notice</c> feed: the same banner the website shows, for example while
    /// Facepunch blocks third-party apps. Shown on the Rust+ sign-in screen and above the main
    /// window.
    ///
    /// Fails closed, unlike <see cref="CloudFeatureFlags"/>: no feed, an older backend or a
    /// malformed answer means no banner.
    /// </summary>
    public static class SiteNotice
    {
        public sealed record Copy(string Title, string Body, string Link);

        public sealed record Notice(string Id, string Level, string? LinkUrl, IReadOnlyDictionary<string, Copy> Copies)
        {
            /// <summary>The text in the app's language, or English.</summary>
            public Copy Text
            {
                get
                {
                    var culture = Properties.Resources.Culture ?? CultureInfo.CurrentUICulture;
                    return Copies.TryGetValue(culture.TwoLetterISOLanguageName, out var c) ? c : Copies["en"];
                }
            }
        }

        /// <summary>What to show now, or null for nothing.</summary>
        public static Notice? Current { get; private set; }

        /// <summary>Raised on the calling thread when <see cref="Current"/> changes.</summary>
        public static event Action? Changed;

        public static async Task RefreshAsync()
        {
            var body = await CloudApiClient.GetPublicAsync("site-notice");
            // A failed request keeps what we had; only an answer can clear it.
            if (body == null) return;

            Current = Parse(body);
            Changed?.Invoke();
        }

        /// <summary>Reads a feed answer. Null when it has no notice or is malformed.</summary>
        internal static Notice? Parse(string body)
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                    return null;

                var id = Str(data, "id");
                if (string.IsNullOrWhiteSpace(id)) return null;
                if (!data.TryGetProperty("copy", out var copy) || copy.ValueKind != JsonValueKind.Object) return null;

                var copies = new Dictionary<string, Copy>(StringComparer.OrdinalIgnoreCase);
                foreach (var lang in copy.EnumerateObject())
                {
                    if (lang.Value.ValueKind != JsonValueKind.Object) continue;
                    var title = Str(lang.Value, "title");
                    var text = Str(lang.Value, "body");
                    if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(text)) continue;
                    copies[lang.Name] = new Copy(title!, text!, Str(lang.Value, "link") ?? "");
                }
                if (!copies.ContainsKey("en")) return null;

                var level = Str(data, "level") ?? "warning";
                if (level is not ("info" or "warning" or "critical")) level = "warning";

                return new Notice(id!, level, SafeLink(Str(data, "link_url")), copies);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>The link only if it is a web address; it comes from the network and gets opened.</summary>
        internal static string? SafeLink(string? url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
                ? uri.AbsoluteUri
                : null;

        private static string? Str(JsonElement el, string name) =>
            el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }
}
