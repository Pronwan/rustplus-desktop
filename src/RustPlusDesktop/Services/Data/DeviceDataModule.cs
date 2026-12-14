using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using RustPlusDesk.Models;

namespace RustPlusDesk.Services.Data
{
    public static class DeviceDataModule
    {
        private static string? _lastSyncedDevicesJson;
        private static string? _lastSyncedServerKey;
        private static ulong _lastSyncedSteamId;

        public static ExportedDeviceDto MapDeviceToDto(SmartDevice d)
            => MapDeviceToDto(d, excludeFakeSandbox: false);

        public static ExportedDeviceDto MapDeviceToDto(SmartDevice d, bool excludeFakeSandbox)
        {
            var dto = new ExportedDeviceDto
            {
                EntityId = d.EntityId,
                Kind = d.Kind,
                Name = d.Name,
                Alias = d.Alias,
                IsGroup = d.IsGroup,
                CustomIconId = d.CustomIconId,
                CustomIconShortName = d.CustomIconShortName,
                // The rule's text stands in until the alarm's real title has been learned.
                InGameAlarmTitle = !string.IsNullOrWhiteSpace(d.InGameAlarmTitle) ? d.InGameAlarmTitle : d.OilRigAlarmTextHint,
                OilRigTrigger = d.OilRigTriggerTarget,
                RelayOwnerSteamId = d.RelayOwnerSteamId?.ToString(),
                RelayOwnerName = d.IsRelayed ? d.RelayOwnerName : null,
                TeamRelayBlocked = d.TeamRelayBlocked
            };

            if (d.IsGroup && d.Children != null && d.Children.Count > 0)
            {
                dto.Children = new List<ExportedDeviceDto>();
                foreach (var child in d.Children)
                {
                    if (excludeFakeSandbox && child.IsFakeSandbox) continue;
                    dto.Children.Add(MapDeviceToDto(child, excludeFakeSandbox));
                }
            }

            return dto;
        }

        public static SmartDevice MapDtoToDevice(ExportedDeviceDto dto)
        {
            var dev = new SmartDevice
            {
                EntityId = dto.EntityId,
                Kind = dto.Kind,
                Name = dto.Name,
                Alias = dto.Alias,
                IsGroup = dto.IsGroup,
                IsMissing = !dto.IsGroup,
                CustomIconId = dto.CustomIconId,
                CustomIconShortName = dto.CustomIconShortName,
                RelayOwnerSteamId = ulong.TryParse(dto.RelayOwnerSteamId, out var relayOwner) && relayOwner != 0 ? relayOwner : null,
                RelayOwnerName = dto.RelayOwnerName,
                TeamRelayBlocked = dto.TeamRelayBlocked
            };
            // A relayed device cannot be read from here, so it is not missing for that reason.
            if (dev.IsRelayed) dev.IsMissing = false;

            if (dto.Children != null && dto.Children.Count > 0)
            {
                foreach (var childDto in dto.Children)
                {
                    dev.Children.Add(MapDtoToDevice(childDto));
                }
            }

            return dev;
        }

        public static int CountActualDevices(IEnumerable<SmartDevice>? devices)
        {
            if (devices == null) return 0;
            int count = 0;
            foreach (var d in devices)
            {
                if (d.IsGroup)
                {
                    if (d.Children != null)
                    {
                        count += CountActualDevices(d.Children);
                    }
                }
                else
                {
                    count++;
                }
            }
            return count;
        }

        public static int CountActualDevices(IEnumerable<ExportedDeviceDto>? dtos)
        {
            if (dtos == null) return 0;
            int count = 0;
            foreach (var d in dtos)
            {
                if (d.IsGroup)
                {
                    if (d.Children != null)
                    {
                        count += CountActualDevices(d.Children);
                    }
                }
                else
                {
                    count++;
                }
            }
            return count;
        }

        public static List<ExportedDeviceDto> GetTrimmedDeviceList(List<ExportedDeviceDto> dtos, int maxDevices)
        {
            var result = new List<ExportedDeviceDto>();
            int currentCount = 0;
            foreach (var dto in dtos)
            {
                if (currentCount >= maxDevices)
                    break;

                if (dto.IsGroup)
                {
                    var trimmedGroup = CloneGroupWithLimit(dto, maxDevices - currentCount, out int added);
                    if (added > 0)
                    {
                        result.Add(trimmedGroup);
                        currentCount += added;
                    }
                }
                else
                {
                    result.Add(dto);
                    currentCount++;
                }
            }
            return result;
        }

        private static ExportedDeviceDto CloneGroupWithLimit(ExportedDeviceDto group, int remainingLimit, out int added)
        {
            added = 0;
            var newGroup = new ExportedDeviceDto
            {
                EntityId = group.EntityId,
                Kind = group.Kind,
                Name = group.Name,
                Alias = group.Alias,
                IsGroup = group.IsGroup,
                Children = new List<ExportedDeviceDto>()
            };

            if (group.Children != null)
            {
                foreach (var child in group.Children)
                {
                    if (added >= remainingLimit)
                        break;

                    if (child.IsGroup)
                    {
                        var subGroup = CloneGroupWithLimit(child, remainingLimit - added, out int subAdded);
                        if (subAdded > 0)
                        {
                            newGroup.Children.Add(subGroup);
                            added += subAdded;
                        }
                    }
                    else
                    {
                        newGroup.Children.Add(child);
                        added++;
                    }
                }
            }

            return newGroup;
        }

        public static async Task<int> UploadDevicesSnapshotAsync(string serverKey, ulong steamId, IEnumerable<SmartDevice> devices, OverlaySaveData? canvasOverlay, bool explicitWipe = false)
        {
            if (ServerProfile.IsFakeSandboxServerKey(serverKey))
            {
                return 0;
            }

            var dtoList = new List<ExportedDeviceDto>();
            foreach (var d in devices)
            {
                if (d.IsFakeSandbox) continue;
                dtoList.Add(MapDeviceToDto(d, excludeFakeSandbox: true));
            }

            // Wipe protection: never upload empty device list unless this is an intentional delete.
            if (dtoList.Count == 0 && !explicitWipe)
            {
                return 0;
            }

            // Freemium check
            var syncedCount = 0;
            if (Cloud.CloudAuth.IsCloudAvailable)
            {
                if (!await Auth.SupabaseAuthManager.EnsureFreshSessionAsync()) return 0;
                bool canUpload = TrackingService.CloudSyncEnabled
                              && TrackingService.UploadConsentGiven
                              && await Auth.SupabaseAuthManager.EnsureCloudSyncConsentAsync();
                if (canUpload)
                {
                    int maxDevices = Auth.SupabaseAuthManager.GetMaxDevices();
                    int actualCount = CountActualDevices(dtoList);
                    if (actualCount > maxDevices)
                    {
                        AppendLog($"[devices/cloud] Sync skipped: Smart devices count ({actualCount}/{maxDevices}) exceeds limit for {Auth.SupabaseAuthManager.CurrentTier} tier.");
                    }
                    else
                    {
                        try
                        {
                            var devJson = JsonSerializer.Serialize(dtoList, new JsonSerializerOptions { WriteIndented = false });

                            if (!explicitWipe &&
                                _lastSyncedDevicesJson == devJson &&
                                _lastSyncedServerKey == serverKey &&
                                _lastSyncedSteamId == steamId)
                            {
                                return 0; // Skip uploading if nothing has changed
                            }

                            var payload = new
                            {
                                server_key = serverKey,
                                steam_id = steamId.ToString(),
                                smart_devices = new
                                {
                                    device_data = devJson,
                                    // How far the pairing import has got. A device the cloud
                                    // paired after this is kept by the platform even though this
                                    // tree, built before the app imported it, leaves it out.
                                    pairings_as_of = Cloud.CloudPairingImporter.Cursor,
                                }
                            };
                            await Auth.SupabaseAuthManager.CallEdgeFunctionAsync("overlay", System.Net.Http.HttpMethod.Post, payload);

                            _lastSyncedDevicesJson = devJson;
                            _lastSyncedServerKey = serverKey;
                            _lastSyncedSteamId = steamId;

                            syncedCount = actualCount;
                        }
                        catch (Exception ex)
                        {
                            // A conflict means the account has no Steam link.
                            // Retrying cannot fix it, so it is reported once and
                            // sync pauses rather than failing on every change.
                            if (Cloud.CloudSteamLink.HandleSyncConflict(ex))
                                return syncedCount;

                            AppendLog($"[Cloud/Error] Syncing devices to the cloud failed: {ex.Message}");
                        }
                    }
                }
            }

            // Local JSON: merge devices into existing local overlay to preserve strokes/icons/texts.
            // Do NOT overwrite drawing data with empty strokes from this sync path.
            var localData = OverlayDataModule.LoadLocalOverlay(serverKey, steamId)
                         ?? new OverlaySaveData
                         {
                             Strokes         = canvasOverlay?.Strokes ?? new(),
                             Routes          = canvasOverlay?.Routes ?? new(),
                             ImportedRouteIds = canvasOverlay?.ImportedRouteIds ?? new(),
                             Icons           = canvasOverlay?.Icons   ?? new(),
                             Texts           = canvasOverlay?.Texts   ?? new(),
                             Space           = canvasOverlay?.Space,
                             LastUpdatedUnix = DataManager.UnixNow()
                         };

            localData.Devices.Clear();
            foreach (var d in dtoList)
                localData.Devices.Add(d);

            OverlayDataModule.SaveLocalOverlay(serverKey, steamId, localData);
            return syncedCount;
        }

        /// <summary>
        /// The team's smart devices for a server, already de-duplicated by entity id
        /// on the server, for the import picker. Each unique device is returned with
        /// the owner it was first seen under. Empty when cloud is unavailable.
        /// </summary>
        public static async Task<List<(ExportedDeviceDto Device, ulong OwnerSteamId, string OwnerName)>> FetchTeamDevicesAsync(string serverKey)
        {
            var result = new List<(ExportedDeviceDto, ulong, string)>();

            if (!Cloud.CloudAuth.IsCloudAvailable) return result;
            if (!await Auth.SupabaseAuthManager.EnsureFreshSessionAsync()) return result;

            try
            {
                var query = new Dictionary<string, string> { ["server_key"] = serverKey };
                var body = await Auth.SupabaseAuthManager.CallEdgeFunctionAsync(
                    "team-devices", System.Net.Http.HttpMethod.Get, null, query);

                using var doc = JsonDocument.Parse(body);
                if (!doc.RootElement.TryGetProperty("data", out var data)) return result;
                if (!data.TryGetProperty("devices", out var devices) || devices.ValueKind != JsonValueKind.Array) return result;

                foreach (var d in devices.EnumerateArray())
                {
                    if (!d.TryGetProperty("entity_id", out var eidEl) || !eidEl.TryGetUInt32(out var entityId) || entityId == 0)
                        continue;

                    var dto = new ExportedDeviceDto
                    {
                        EntityId = entityId,
                        Kind = Str(d, "kind"),
                        Name = Str(d, "name"),
                        Alias = Str(d, "alias"),
                        IsGroup = false,
                        Children = null,
                        CustomIconId = (d.TryGetProperty("custom_icon_id", out var ci) && ci.ValueKind == JsonValueKind.Number && ci.TryGetInt32(out var ciId)) ? ciId : (int?)null,
                        CustomIconShortName = Str(d, "custom_icon_short_name"),
                        TeamRelayBlocked = d.TryGetProperty("team_relay_blocked", out var blocked) && blocked.ValueKind == JsonValueKind.True,
                    };

                    ulong ownerSteamId = (d.TryGetProperty("owner_steam_id", out var os) && os.ValueKind == JsonValueKind.String && ulong.TryParse(os.GetString(), out var oid)) ? oid : 0;
                    string ownerName = Str(d, "owner_name") ?? (ownerSteamId != 0 ? ownerSteamId.ToString() : "");

                    result.Add((dto, ownerSteamId, ownerName));
                }
            }
            catch (Exception ex)
            {
                AppendLog($"[dev/import/team] fetch failed: {ex.Message}");
            }

            return result;
        }

        private static string? Str(JsonElement el, string prop) =>
            el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static void AppendLog(string msg)
        {
            if (System.Windows.Application.Current != null)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    if (System.Windows.Application.Current.MainWindow is RustPlusDesk.Views.MainWindow mainWin)
                    {
                        mainWin.AppendLog(msg);
                    }
                });
            }
        }
    }
}
