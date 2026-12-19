using System.Collections.Generic;

namespace Olympus_2.Models.Imaging;

public static partial class ImageSeriesManager
{
    /// <summary>
    /// The test series of other units whose images name the same make and model (DICOM Manufacturer and Manufacturer's Model Name,
    /// compared ignoring case), newest first: the peers a phantom analysis is compared with (B4.02).
    /// </summary>
    public static List<ImageSeries> SameModelOtherUnits(int unitId, string manufacturer, string model) =>
        Read("s.UnitID <> $u AND s.Kind = 'Test' AND s.Manufacturer = $make COLLATE NOCASE AND s.Model = $model COLLATE NOCASE", Newest,
            ("$u", unitId), ("$make", manufacturer.Trim()), ("$model", model.Trim()));
}
