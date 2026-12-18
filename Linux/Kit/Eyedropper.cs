using Tmds.DBus.Protocol;
using Avalonia.Layout;

namespace KillerFamily.Compat
{
    /// <summary>Asks the desktop for the color under the next click. Only the desktop may read the screen on Wayland,
    /// so this goes through its portal, and a desktop without one has no eyedropper.</summary>
    internal static class ScreenColor
    {
        private const string Portal = "org.freedesktop.portal.Desktop", Root = "/org/freedesktop/portal/desktop", Screenshot = "org.freedesktop.portal.Screenshot";
        private static Task<bool>? _offered;

        /// <summary>Whether the desktop has a color picker. Asked once.</summary>
        internal static Task<bool> Offered => _offered ??= Ask();

        private static async Task<bool> Ask()
        {
            try
            {
                var bus = DBusConnection.Session;
                await bus.ConnectAsync();
                return await bus.CallMethodAsync(Version(bus), static (m, _) => m.GetBodyReader().ReadVariantValue().GetUInt32(), null) >= 2;
            }
            catch { return false; }   // no session bus, no portal, or a portal without screenshots

            static MessageBuffer Version(DBusConnection bus)
            {
                using var w = bus.GetMessageWriter();
                w.WriteMethodCallHeader(Portal, Root, "org.freedesktop.DBus.Properties", "Get", "ss", MessageFlags.None);
                w.WriteString(Screenshot);
                w.WriteString("version");
                return w.CreateMessage();
            }
        }

        /// <summary>The color the user clicked, or null when they left without one.</summary>
        internal static async Task<Color?> Pick()
        {
            try
            {
                // Its own connection: the shared one does not tell its name, which is part of the answer's address.
                using var bus = new DBusConnection(DBusAddress.Session!);
                await bus.ConnectAsync();
                string token = "killer" + Guid.NewGuid().ToString("N");
                string request = $"{Root}/request/{bus.UniqueName![1..].Replace('.', '_')}/{token}";
                var answer = new TaskCompletionSource<Color?>(TaskCreationOptions.RunContinuationsAsynchronously);
                // Listening starts before the call, so a quick answer is not missed.
                using var watch = await bus.WatchSignalAsync<Color?>(Portal, request, "org.freedesktop.portal.Request", "Response", static (m, _) => Read(m),
                    (Exception? lost, Color? color) => answer.TrySetResult(lost == null ? color : null), null, false, ObserverFlags.EmitOnConnectionDispose);
                await bus.CallMethodAsync(Call(bus, token));
                return await answer.Task;
            }
            catch { return null; }

            static MessageBuffer Call(DBusConnection bus, string token)
            {
                using var w = bus.GetMessageWriter();
                w.WriteMethodCallHeader(Portal, Root, Screenshot, "PickColor", "sa{sv}", MessageFlags.None);
                w.WriteString("");
                w.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = token });
                return w.CreateMessage();
            }
            static Color? Read(Message m)
            {
                var body = m.GetBodyReader();
                if (body.ReadUInt32() != 0 || !body.ReadDictionaryOfStringToVariantValue().TryGetValue("color", out var rgb)) return null;
                byte At(int i) => (byte)Math.Round(Math.Clamp(rgb.GetItem(i).GetDouble(), 0, 1) * 255);
                return Color.FromRgb(At(0), At(1), At(2));
            }
        }
    }

    /// <summary>The color picker's wide eyedropper button: its face takes the hover fill, its icon keeps the accent.</summary>
    internal static class EyedropperLook
    {
        internal static ControlTemplate Template(IBrush hover) => new(typeof(Button)) { Make = owner =>
        {
            var shown = new ContentPresenter { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            shown.Bind(ContentPresenter.ContentProperty, owner.GetObservable(ContentControl.ContentProperty));
            var face = new Border { CornerRadius = new(4), Child = shown };
            face.Bind(Border.BorderBrushProperty, owner.GetObservable(TemplatedControl.BorderBrushProperty));
            face.Bind(Border.BorderThicknessProperty, owner.GetObservable(TemplatedControl.BorderThicknessProperty));
            void Paint() => face.Background = owner.IsPointerOver ? hover : owner.Background;
            owner.PointerEntered += (_, _) => Paint(); owner.PointerExited += (_, _) => Paint();
            Paint();
            return face;
        } };
    }
}
