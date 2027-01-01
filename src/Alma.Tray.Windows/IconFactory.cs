using Alma.Contracts;

namespace Alma.Tray.Windows;

/// <summary>Ícones de status desenhados em memória (sem assets binários).</summary>
public static class IconFactory
{
    private static readonly IReadOnlyList<System.Drawing.Icon> Icons = CreateIcons();

    public static System.Drawing.Icon For(AlmaServiceState state) =>
        Icons[TrayStateMapper.StatusColor(state)];

    private static IReadOnlyList<System.Drawing.Icon> CreateIcons()
    {
        // Verde, cinza, amarelo, vermelho — ordem definida por TrayStateMapper.StatusColor.
        System.Drawing.Color[] colors =
        [
            System.Drawing.Color.FromArgb(46, 204, 113),
            System.Drawing.Color.FromArgb(128, 128, 128),
            System.Drawing.Color.FromArgb(241, 196, 15),
            System.Drawing.Color.FromArgb(231, 76, 60),
        ];

        return colors.Select(CreateCircleIcon).ToArray();
    }

    private static System.Drawing.Icon CreateCircleIcon(System.Drawing.Color color)
    {
        using var bitmap = new System.Drawing.Bitmap(32, 32);
        using var graphics = System.Drawing.Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.Clear(System.Drawing.Color.Transparent);

        using var brush = new System.Drawing.SolidBrush(color);
        graphics.FillEllipse(brush, 4, 4, 24, 24);

        return System.Drawing.Icon.FromHandle(bitmap.GetHicon());
    }
}
