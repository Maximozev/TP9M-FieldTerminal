namespace FieldTerminal.Core;

// Written by tools/hand_preview/write_units.py from units.json, which fit_grip.py and fit_thumbs.py fill. Do not change it by hand.
public sealed partial record DeviceUnit
{
    private static Grip RuggedGrip => new(-0.1948f, -0.0865f, 0.0336f, new(0.2416f, -0.7043f, -0.6527f, 0.1399f),
        [[12.7f, 2.7f, 31.5f], [24.1f, 1.4f, 6.2f], [19.8f, 17.8f, 5.3f], [24.9f, 12.1f, 17.4f]], 0.0f);

    private static Turn RuggedWipeTurn => new(0.0940f, 0.0535f, 0.2571f, 0.9603f);
    private static (float, float, float) RuggedWipeElbow => (0.22f, -1.78f, 0.17f);

    private static Thumbs RuggedThumbs => new(
        LeftRest: new(new(0.8299f, 0.4749f, -0.0289f, 0.2915f), 29.2f, 57.4f),
        LeftHover: new(new(0.7288f, 0.5772f, 0.0774f, 0.3601f), 42.6f, 46.6f),
        OnPower: new(new(0.7532f, 0.5654f, 0.0797f, 0.3265f), 49.5f, 58.3f),
        RightRest: new(new(0.8114f, 0.4584f, 0.0230f, 0.3619f), 30.7f, 54.5f),
        OverOk: new(new(0.7674f, 0.4889f, 0.1647f, 0.3806f), 41.4f, 32.2f),
        OverUp: new(new(0.7690f, 0.4519f, 0.1233f, 0.4351f), 34.6f, 35.8f),
        OverDown: new(new(0.7507f, 0.4380f, 0.2272f, 0.4393f), 36.9f, 39.6f),
        OverLeft: new(new(0.8592f, 0.4300f, 0.1852f, 0.2064f), 21.7f, 30.1f),
        OverRight: new(new(0.7006f, 0.5330f, 0.1369f, 0.4543f), 49.6f, 50.5f),
        OnOk: new(new(0.8170f, 0.5383f, 0.1448f, 0.1474f), 43.3f, 37.4f),
        OnUp: new(new(0.8129f, 0.4775f, 0.1068f, 0.3159f), 38.5f, 38.4f),
        OnDown: new(new(0.7929f, 0.5179f, 0.2144f, 0.2391f), 45.3f, 36.3f),
        OnLeft: new(new(0.8795f, 0.4362f, 0.1702f, 0.0855f), 20.6f, 40.2f),
        OnRight: new(new(0.7697f, 0.5742f, 0.1312f, 0.2464f), 50.0f, 55.1f));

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
