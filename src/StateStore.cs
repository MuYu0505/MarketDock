using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace MarketDock
{
    /// <summary>Owns the user's watchlist, pinned symbols and small preferences.</summary>
    public sealed class StateStore
    {
        public const int MaxPinned = 7;

        private readonly object _sync = new object();
        private readonly string _statePath;
        private readonly string _dataDir;
        public AppState State { get; private set; }
        public string DataDir { get { return _dataDir; } }
        public string StatePath { get { return _statePath; } }
        public event Action Changed;
        public bool SaveFailed { get; private set; }

        public StateStore(string dataDir = null)
        {
            _dataDir = dataDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarketDock");
            _statePath = Path.Combine(_dataDir, "state.json");
            Directory.CreateDirectory(_dataDir);
            State = Load();
        }

        private AppState Load()
        {
            if (!File.Exists(_statePath)) return CreateDefault();
            try
            {
                var serializer = NewSerializer();
                var loaded = serializer.Deserialize<AppState>(File.ReadAllText(_statePath, Encoding.UTF8));
                if (loaded == null) return CreateDefault();
                if (loaded.Favorites == null) loaded.Favorites = new List<FavoriteItem>();
                if (loaded.PinnedIds == null) loaded.PinnedIds = new List<string>();
                // Remove malformed or duplicate rows, never the whole user list.
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var clean = new List<FavoriteItem>();
                foreach (var f in loaded.Favorites)
                {
                    if (f == null || string.IsNullOrWhiteSpace(f.Id) || string.IsNullOrWhiteSpace(f.Symbol)) continue;
                    if (!seen.Add(f.Id)) continue;
                    if (string.IsNullOrWhiteSpace(f.Name)) f.Name = f.Symbol;
                    if (string.IsNullOrWhiteSpace(f.Market)) f.Market = "行情";
                    if (string.IsNullOrWhiteSpace(f.Source)) f.Source = f.Id.StartsWith("okx:", StringComparison.Ordinal) ? Catalog.SrcOkx : Catalog.SrcYahoo;
                    f.BandCode = Catalog.DeriveBandCode(f);
                    clean.Add(f);
                }
                loaded.Favorites = clean;
                loaded.PinnedIds = loaded.PinnedIds.Where(id => seen.Contains(id)).Distinct().Take(MaxPinned).ToList();
                if (loaded.Version < 1) { loaded.Version = 1; loaded.ShowBand = true; loaded.AutoStart = true; }
                // A hidden band is only a temporary tray-toggle state. Launching the app again
                // (or clicking its tray icon) must always wake the taskbar strip.
                loaded.ShowBand = true;
                return loaded;
            }
            catch (Exception ex)
            {
                try { File.Copy(_statePath, _statePath + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true); } catch { }
                try { File.WriteAllText(Path.Combine(_dataDir, "state-load-error.txt"), ex.ToString(), Encoding.UTF8); } catch { }
                return CreateDefault();
            }
        }

        private static AppState CreateDefault()
        {
            var state = new AppState
            {
                Version = 2, AutoStart = true, ShowBand = true,
                Favorites = Catalog.CreateDefaults(),
                PinnedIds = Catalog.DefaultPinnedIds().ToList()
            };
            return state;
        }

        public static JavaScriptSerializer NewSerializer()
        {
            var serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            serializer.RecursionLimit = 200;
            return serializer;
        }

        public void EnsureSaved()
        {
            lock (_sync)
            {
                if (!File.Exists(_statePath)) SaveLocked();
            }
        }

        private void SaveLocked()
        {
            try
            {
                Directory.CreateDirectory(_dataDir);
                State.Version = 2;
                string tmp = _statePath + ".tmp";
                File.WriteAllText(tmp, NewSerializer().Serialize(State), new UTF8Encoding(false));
                if (File.Exists(_statePath))
                {
                    try { File.Replace(tmp, _statePath, null); }
                    catch
                    {
                        File.Copy(tmp, _statePath, true);
                        File.Delete(tmp);
                    }
                }
                else File.Move(tmp, _statePath);
                SaveFailed = false;
            }
            catch (Exception ex)
            {
                SaveFailed = true;
                try { File.AppendAllText(Path.Combine(_dataDir, "state-save-error.txt"), DateTime.Now.ToString("s") + " " + ex + Environment.NewLine, Encoding.UTF8); } catch { }
            }
        }

        public FavoriteItem[] SnapshotFavorites()
        {
            lock (_sync)
            {
                return State.Favorites.Select(f => f.Clone()).ToArray();
            }
        }

        public string[] SnapshotPinnedIds()
        {
            lock (_sync) return State.PinnedIds.ToArray();
        }

        public bool ContainsFavorite(string id)
        {
            lock (_sync) return State.Favorites.Any(f => f.Id == id);
        }

        public bool AddFavorite(FavoriteItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Id)) return false;
            bool changed;
            lock (_sync)
            {
                if (State.Favorites.Any(f => f.Id == item.Id)) return false;
                var copy = item.Clone();
                copy.BandCode = Catalog.DeriveBandCode(copy);
                State.Favorites.Add(copy);
                SaveLocked();
                changed = true;
            }
            if (changed) RaiseChanged();
            return changed;
        }

        public bool RemoveFavorite(string id)
        {
            bool changed;
            lock (_sync)
            {
                changed = State.Favorites.RemoveAll(f => f.Id == id) > 0;
                if (changed)
                {
                    State.PinnedIds.Remove(id);
                    SaveLocked();
                }
            }
            if (changed) RaiseChanged();
            return changed;
        }

        /// <summary>Returns "pinned", "unpinned", "limit" or "missing".</summary>
        public string TogglePinned(string id)
        {
            string result;
            lock (_sync)
            {
                if (!State.Favorites.Any(f => f.Id == id)) return "missing";
                if (State.PinnedIds.Contains(id))
                {
                    State.PinnedIds.Remove(id);
                    result = "unpinned";
                }
                else
                {
                    if (State.PinnedIds.Count >= MaxPinned) return "limit";
                    State.PinnedIds.Add(id);
                    result = "pinned";
                }
                SaveLocked();
            }
            RaiseChanged();
            return result;
        }

        /// <summary>Move a pinned instrument one slot left/right in the taskbar strip.</summary>
        public bool MovePinned(string id, int delta)
        {
            bool changed = false;
            lock (_sync)
            {
                int from = State.PinnedIds.IndexOf(id);
                int to = from + delta;
                if (from >= 0 && delta != 0 && to >= 0 && to < State.PinnedIds.Count)
                {
                    State.PinnedIds.RemoveAt(from);
                    State.PinnedIds.Insert(to, id);
                    SaveLocked();
                    changed = true;
                }
            }
            if (changed) RaiseChanged();
            return changed;
        }

        /// <summary>Move a pinned instrument to an absolute zero-based slot (used by drag-to-reorder).</summary>
        public bool MovePinnedTo(string id, int targetIndex)
        {
            bool changed = false;
            lock (_sync)
            {
                int from = State.PinnedIds.IndexOf(id);
                int to = Math.Max(0, Math.Min(targetIndex, State.PinnedIds.Count - 1));
                if (from >= 0 && from != to)
                {
                    string moved = State.PinnedIds[from];
                    State.PinnedIds.RemoveAt(from);
                    State.PinnedIds.Insert(to, moved);
                    SaveLocked();
                    changed = true;
                }
            }
            if (changed) RaiseChanged();
            return changed;
        }

        /// <summary>
        /// Reorder a watchlist row (pinned or unpinned). If it is pinned, its taskbar slot is
        /// adjusted to follow its new position relative to the other pinned rows.
        /// </summary>
        public bool MoveFavoriteTo(string id, int targetIndex)
        {
            bool changed = false;
            lock (_sync)
            {
                int from = State.Favorites.FindIndex(f => f.Id == id);
                int to = Math.Max(0, Math.Min(targetIndex, State.Favorites.Count - 1));
                if (from >= 0 && from != to)
                {
                    FavoriteItem item = State.Favorites[from];
                    State.Favorites.RemoveAt(from);
                    State.Favorites.Insert(to, item);
                    if (State.PinnedIds.Contains(id))
                    {
                        State.PinnedIds.Remove(id);
                        int insertPinned = 0;
                        foreach (var fav in State.Favorites)
                        {
                            if (fav.Id == id) break;
                            if (State.PinnedIds.Contains(fav.Id)) insertPinned++;
                        }
                        if (insertPinned > State.PinnedIds.Count) insertPinned = State.PinnedIds.Count;
                        State.PinnedIds.Insert(insertPinned, id);
                    }
                    SaveLocked();
                    changed = true;
                }
            }
            if (changed) RaiseChanged();
            return changed;
        }

        public void SetShowBand(bool show)
        {
            lock (_sync)
            {
                if (State.ShowBand == show) return;
                State.ShowBand = show;
                SaveLocked();
            }
            RaiseChanged();
        }

        public void SetAutoStart(bool on)
        {
            lock (_sync)
            {
                State.AutoStart = on;
                SaveLocked();
            }
        }

        public void SetPinPanel(bool pinned)
        {
            lock (_sync)
            {
                if (State.PinPanel == pinned) return;
                State.PinPanel = pinned;
                SaveLocked();
            }
        }

        public void SetDisplay(bool light, bool compact, bool floating)
        {
            lock (_sync)
            {
                State.LightTheme = light;
                State.Compact = compact;
                State.Floating = floating;
                SaveLocked();
            }
            RaiseChanged();
        }

        public void SetFloatPosition(double x, double y)
        {
            lock (_sync) { State.FloatX = x; State.FloatY = y; SaveLocked(); }
        }

        public void SetPreferences(string id, string group, AlertRule alerts)
        {
            lock (_sync)
            {
                var item = State.Favorites.Find(f => f.Id == id);
                if (item == null) return;
                item.Group = (group ?? "").Trim();
                item.Alerts = alerts != null && alerts.Any() ? alerts.Copy() : null;
                SaveLocked();
            }
            RaiseChanged();
        }

        // Every threshold is independent. Consume it before sending the notification.
        public string CheckAlert(Quote q, string error, DateTime now)
        {
            if (q == null || !QuoteHealth.CanAlert(q, error, now)) return null;
            string message;
            lock (_sync)
            {
                var f = State.Favorites.Find(x => x.Id == q.Id);
                if (f == null || f.Alerts == null) return null;
                message = f.Alerts.Consume(q);
                if (message == null) return null;
                if (!f.Alerts.Any()) f.Alerts = null;
                message = f.Symbol + "  " + Fmt.Price(q.Price, f) + "  " + message;
                SaveLocked();
            }
            RaiseChanged();
            return message;
        }

        private void RaiseChanged()
        {
            var handler = Changed;
            if (handler != null) handler();
        }
    }
}
