using Avalonia.Headless.XUnit;
using Olympus_2.Models.Cbt;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using SkiaSharp;

namespace Olympus_2.Tests.Simulation;

/// <summary>SRD-10: Add to CBT… puts the slice on screen (stamped SIMULATED) or an exercise that opens the study into a CBT section.</summary>
public class AddToCbtTests
{
    private static byte[] GreyPng(int width = 200, int height = 120)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(new SKColor(128, 128, 128));
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    [Fact]
    public void The_stamp_marks_the_top_left_and_keeps_the_size()
    {
        var stamped = SimulatedStamp.Stamp(GreyPng());
        using var bitmap = SKBitmap.Decode(stamped);
        Assert.Equal(200, bitmap.Width);
        Assert.Equal(120, bitmap.Height);
        Assert.NotEqual(new SKColor(128, 128, 128), bitmap.GetPixel(4, 4));        // the dark band
        Assert.Equal(new SKColor(128, 128, 128), bitmap.GetPixel(190, 110));
        Assert.Same(Array.Empty<byte>(), SimulatedStamp.Stamp(Array.Empty<byte>()));
    }

    [Fact]
    public void An_exercise_goes_to_the_chosen_section_and_opens_the_study()
    {
        using var db = TestDatabase.Create();
        var section = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Section, "CT"));
        var choices = StudyScreenViewModel.CbtSections();
        Assert.Equal("Physics › CT", Assert.Single(choices).Path);

        var sheet = new AddToCbtViewModel("ACR 464", "1.2.3", null, choices);
        Assert.False(sheet.CanAddPicture);
        Assert.True(sheet.AsExercise);
        sheet.SaveCommand.Execute(null);
        Assert.Equal("Choose the CBT section.", sheet.Message);

        var closed = (bool?)null;
        sheet.Closer = saved => closed = saved;
        sheet.Section = choices[0];
        sheet.Caption = "Find the lowest dose that passes.";
        sheet.SaveCommand.Execute(null);

        Assert.True(closed);
        var item = CbtLibrary.Get(sheet.Added!.Value.ItemId)!;
        Assert.Equal((CbtKinds.Exercise, section, CbtExercise.SimRad("1.2.3"), "ACR 464"), (item.Kind, item.ParentId!.Value, item.Url!, item.Title));
    }

    [AvaloniaFact]
    public void A_picture_is_copied_into_the_CBT_folder()
    {
        using var db = TestDatabase.Create();
        CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Section, "CT"));
        var sheet = new AddToCbtViewModel("ACR 464 · 120 kV", "1.2.3", SimulatedStamp.Stamp(GreyPng()), StudyScreenViewModel.CbtSections());
        Assert.True(sheet.AsPicture);
        sheet.Section = sheet.Sections[0];
        sheet.SaveCommand.Execute(null);

        var item = CbtLibrary.Get(sheet.Added!.Value.ItemId)!;
        Assert.Equal(CbtKinds.Picture, item.Kind);
        Assert.True(File.Exists(item.ResolvedFile));
        CbtLibrary.Delete(item.Id);
    }
}
