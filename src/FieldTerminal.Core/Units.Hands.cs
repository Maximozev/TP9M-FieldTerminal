namespace FieldTerminal.Core;

// Written by tools/hand_preview/write_units.py from units.json, which fit_grip.py and fit_thumbs.py fill. Do not change it by hand.
public sealed partial record DeviceUnit
{
    private static Grip RuggedGrip => new(-0.1919f, -0.0756f, 0.0440f, new(0.3560f, -0.7762f, -0.4749f, 0.2128f),
        [[11.7f, 11.2f, 7.2f], [11.2f, 18.5f, 10.2f], [19.4f, 14.8f, 7.4f], [34.9f, 15.3f, 4.3f]], -26.5f);

    private static Turn RuggedWipeTurn => new(0.2965f, 0.1599f, 0.2353f, 0.9117f);
    private static (float, float, float) RuggedWipeElbow => (0.22f, -1.78f, 0.17f);

    private static Thumbs RuggedThumbs => new(
        LeftRest: new(new(0.7734f, 0.3234f, 0.0241f, 0.5448f), 27.8f, 37.1f),
        LeftHover: new(new(0.8585f, 0.4751f, 0.0745f, 0.1779f), 18.2f, 56.7f),
        OnPower: new(new(0.8045f, 0.4638f, 0.1152f, 0.3526f), 35.8f, 56.4f),
        RightRest: new(new(0.8511f, 0.3225f, 0.0930f, 0.4037f), 20.3f, 35.5f),
        OverOk: new(new(0.7916f, 0.3913f, 0.2113f, 0.4190f), 27.6f, 23.1f),
        OverUp: new(new(0.7859f, 0.2965f, 0.2068f, 0.5017f), 12.9f, 30.4f),
        OverDown: new(new(0.7305f, 0.3610f, 0.2673f, 0.5144f), 29.6f, 24.9f),
        OverLeft: new(new(0.8093f, 0.3239f, 0.2514f, 0.4206f), 14.9f, 22.3f),
        OverRight: new(new(0.7221f, 0.4630f, 0.1469f, 0.4925f), 44.8f, 34.1f),
        OnOk: new(new(0.7996f, 0.3754f, 0.2142f, 0.4170f), 28.9f, 28.8f),
        OnUp: new(new(0.8367f, 0.3115f, 0.1872f, 0.4097f), 15.1f, 34.2f),
        OnDown: new(new(0.7832f, 0.3856f, 0.2697f, 0.4064f), 27.9f, 34.1f),
        OnLeft: new(new(0.8162f, 0.3378f, 0.2408f, 0.4021f), 21.8f, 25.3f),
        OnRight: new(new(0.7400f, 0.4497f, 0.1597f, 0.4740f), 45.8f, 40.7f));

    private static Grip ConsoleGrip => new(-0.2106f, -0.0442f, 0.0204f, new(0.4000f, -0.7231f, -0.5624f, 0.0289f),
        [[43.5f, 27.4f, 0.1f], [46.9f, 13.3f, 27.5f], [41.0f, 57.8f, 10.3f], [55.6f, 61.3f, 31.0f]], -13.7f);

    private static Turn ConsoleWipeTurn => new(-0.0043f, -0.0497f, 0.5086f, 0.8595f);
    private static (float, float, float) ConsoleWipeElbow => (-0.53f, -1.98f, 0.69f);

    private static Thumbs ConsoleThumbs => new(
        LeftRest: new(new(0.7508f, 0.5848f, 0.1677f, 0.2575f), 34.7f, 13.4f),
        LeftHover: new(new(0.5090f, 0.6649f, 0.2289f, 0.4963f), 56.0f, 61.6f),
        OnPower: new(new(0.5474f, 0.6662f, 0.2374f, 0.4474f), 64.2f, 60.0f),
        RightRest: new(new(0.7504f, 0.5857f, 0.1739f, 0.2522f), 34.1f, 14.6f),
        OverOk: new(new(0.7545f, 0.5788f, 0.1708f, 0.2579f), 29.6f, 11.0f),
        OverUp: new(new(0.7567f, 0.5708f, 0.1573f, 0.2772f), 31.9f, 1.2f),
        OverDown: new(new(0.7264f, 0.5707f, 0.2089f, 0.3208f), 33.8f, 4.2f),
        OverLeft: new(new(0.7736f, 0.6063f, 0.1299f, 0.1306f), 30.1f, 4.7f),
        OverRight: new(new(0.7345f, 0.5781f, 0.1826f, 0.3049f), 32.3f, 9.0f),
        OnOk: new(new(0.7417f, 0.5761f, 0.1848f, 0.2895f), 36.7f, 12.6f),
        OnUp: new(new(0.7491f, 0.5712f, 0.1626f, 0.2936f), 35.7f, 10.5f),
        OnDown: new(new(0.7414f, 0.5827f, 0.1975f, 0.2680f), 37.0f, 8.8f),
        OnLeft: new(new(0.7563f, 0.5774f, 0.1750f, 0.2529f), 33.4f, 13.1f),
        OnRight: new(new(0.7340f, 0.5686f, 0.1805f, 0.3246f), 36.9f, 11.1f));
}
