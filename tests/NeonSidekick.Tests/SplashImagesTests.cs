using System.Reflection;
using NeonSidekick.Files;
using NeonSidekick.UI;

namespace NeonSidekick.Tests;

public class SplashImagesTests
{
    [Fact]
    public void Names_AreTheEmbeddedPictures_UnderThePrefix_InOrdinalOrder()
    {
        var names = SplashImages.Names;

        // The repo's assets\splash rides in the exe (the csproj glob): at least the two of 2026-09-18.
        Assert.NotEmpty(names);
        Assert.All(names, n => Assert.StartsWith(SplashImages.ResourcePrefix, n));
        Assert.All(names, n => Assert.True(ImageFile.IsImagePath(n), n));
        Assert.Equal(names.Order(StringComparer.Ordinal), names);
        Assert.Equal("splash/", SplashImages.ResourcePrefix);
        Assert.Contains("splash/splash_01.png", names);   // the zero-padded names since 2026-09-18
    }

    /// <summary>
    /// The shared copy (2026-11-23: set_splash_image's and the picture menus'): its own name or the one given, <c>-2</c> on a clash, never
    /// over a file; refused for no picture or one already in the folder; the folder made.
    /// </summary>
    [Fact]
    public void Add_CopiesIntoTheFolder_NeverOverAFile()
    {
        string dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
        string folder = Path.Combine(dir, "splash");
        string picture = Path.Combine(dir, "Cat.png");
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(picture, Fakes.FakeHeadlessBrowser.TinyPng);
            File.WriteAllText(Path.Combine(dir, "notes.txt"), "x");
            string otherCat = Path.Combine(dir, "other", "Cat.png");   // the same name, other bytes
            Directory.CreateDirectory(Path.GetDirectoryName(otherCat)!);
            File.WriteAllBytes(otherCat, [.. Fakes.FakeHeadlessBrowser.TinyPng, 0]);

            var first = SplashImages.Add(folder, picture);
            Assert.Equal((SplashAddResult.Added, Path.Combine(folder, "Cat.png"), true), (first.Result, first.Target, first.Only));
            Assert.Equal(SplashAddResult.Already, SplashImages.Add(folder, picture).Result);   // review #60: the same bytes, no Cat-2 copy
            var second = SplashImages.Add(folder, otherCat);
            Assert.Equal((SplashAddResult.Added, Path.Combine(folder, "Cat-2.png"), false), (second.Result, second.Target, second.Only));
            Assert.Equal(SplashAddResult.Already, SplashImages.Add(folder, otherCat).Result);   // stepped past Cat.png to its twin, Cat-2
            Assert.Equal(Path.Combine(folder, "hero.png"), SplashImages.Add(folder, picture, "hero").Target);
            Assert.Equal(SplashAddResult.Already, SplashImages.Add(folder, first.Target).Result);
            Assert.Equal(SplashAddResult.NotAnImage, SplashImages.Add(folder, Path.Combine(dir, "notes.txt")).Result);
            Assert.Equal(3, Directory.GetFiles(folder).Length);

            // A name taken after the look (the last-7 review's #39: two adds at once), stood in for by a folder of that name: the next one.
            Directory.CreateDirectory(Path.Combine(folder, "Dog.png"));
            string dog = Path.Combine(dir, "Dog.png");
            File.WriteAllBytes(dog, Fakes.FakeHeadlessBrowser.TinyPng);
            var dogAdd = SplashImages.Add(folder, dog);
            Assert.Equal((SplashAddResult.Added, Path.Combine(folder, "Dog-2.png")), (dogAdd.Result, dogAdd.Target));
            Assert.Equal(Fakes.FakeHeadlessBrowser.TinyPng, File.ReadAllBytes(dogAdd.Target));   // the stream rewound for the second try (review #39)

            // A source gone before the add opens it (review #39): failed, and nothing lands in the folder.
            int before = Directory.GetFiles(folder).Length;
            var gone = SplashImages.Add(folder, Path.Combine(dir, "Gone.png"));
            Assert.Equal(SplashAddResult.Failed, gone.Result);
            Assert.Equal(before, Directory.GetFiles(folder).Length);

            // Every name taken (review #39): failed, with a detail that says so.
            string bird = Path.Combine(dir, "Bird.png");
            File.WriteAllBytes(bird, Fakes.FakeHeadlessBrowser.TinyPng);
            Directory.CreateDirectory(Path.Combine(folder, "Bird.png"));
            for (int i = 2; i <= SplashImages.CopyTries + 1; i++)
            {
                Directory.CreateDirectory(Path.Combine(folder, "Bird-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png"));
            }

            var birdAdd = SplashImages.Add(folder, bird);
            Assert.Equal((SplashAddResult.Failed, Images.ImageText.SplashNamesTaken("Bird")), (birdAdd.Result, birdAdd.Detail));
            Assert.Equal(before, Directory.GetFiles(folder).Length);

            // "Already there" by the folder's own case rule (review #25): another case is the same folder only where the disk ignores case.
            string otherCase = Path.Combine(dir, "SPLASH", "Cat.png");
            using (Files.CaseRule.Override(_ => false))
            {
                Assert.Equal(SplashAddResult.Already, SplashImages.Add(folder, otherCase).Result);
            }

            using (Files.CaseRule.Override(_ => true))
            {
                // Not refused by the folder rule; a name of its own, since on this disk it is Cat.png's bytes (review #60's check would say Already).
                Assert.Equal(SplashAddResult.Added, SplashImages.Add(folder, otherCase, "other-case").Result);
            }

            // A name that cleans to nothing but dots (#60): the fallback stem.
            Assert.Equal(Path.Combine(folder, SplashImages.FallbackStem + ".png"), SplashImages.Add(folder, picture, "..").Target);
            Assert.Equal(Path.Combine(folder, SplashImages.FallbackStem + "-2.png"), SplashImages.Add(folder, otherCat, ".png").Target);
            Assert.Equal("splash", SplashImages.FallbackStem);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void FromDirectory_IsTheFoldersPictures_InNameOrder_LoadedFromDisk_OrNull()
    {
        // The profile's own splash folder (later on 2026-09-19): image files alone, ordinal order; null without one.
        string dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Null(SplashImages.FromDirectory(dir));   // missing
            Directory.CreateDirectory(dir);
            Assert.Null(SplashImages.FromDirectory(dir));   // empty
            File.WriteAllText(Path.Combine(dir, "prompt.txt"), "notes");
            Assert.Null(SplashImages.FromDirectory(dir));   // no picture
            File.WriteAllBytes(Path.Combine(dir, "b.bmp"), App.SmokeChecks.SolidBmp(4, 2));
            File.WriteAllBytes(Path.Combine(dir, "A.BMP"), App.SmokeChecks.SolidBmp(6, 3));
            File.WriteAllText(Path.Combine(dir, "broken.png"), "not a picture");

            var source = SplashImages.FromDirectory(dir);

            Assert.NotNull(source);
            Assert.Equal(["A.BMP", "b.bmp", "broken.png"], source.Names);
            var a = source.Load("A.BMP");
            Assert.NotNull(a);
            Assert.Equal((6, 3), (a.Width, a.Height));
            Assert.Null(source.Load("broken.png"));   // the codecs refuse it: nothing drawn, never a throw
            Assert.Null(source.Load("missing.bmp"));
            Assert.Equal("splash", SplashImages.ProfileFolderName);   // under the profile until 2026-10-10, "splash_images" under images until 2026-10-20
            Assert.Equal("Splash: 1 picture from " + dir, SplashImages.FolderLogLine(1, dir));
            Assert.Equal("Splash: 3 pictures from " + dir, SplashImages.FolderLogLine(3, dir));
            Assert.Equal(dir, source.Directory);   // the folder the names are files in: what Delete Delete removes from (2026-09-24)
            Assert.Null(SplashImages.Source.Directory);   // the embedded set has none: never deleted
            Assert.Equal("Splash: moved a.png to b.png", SplashImages.DeletedLogLine("a.png", "b.png"));
            Assert.Equal("Splash: could not move " + dir + " to .trash: IOException: busy", SplashImages.DeleteFailedLogLine(dir, new IOException("busy")));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void SetAside_MovesThePictureIntoDotTrash_NumberingAClash_AndTheFolderNeverOffersIt()
    {
        // Delete Delete's move (2026-09-24, the user's call over a delete): into splash\.trash, an earlier one kept.
        string dir = Path.Combine(Path.GetTempPath(), "NeonSidekick.Tests", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "a.bmp"), App.SmokeChecks.SolidBmp(4, 2));
            string bin = Path.Combine(dir, SplashImages.TrashFolderName);

            string first = SplashImages.SetAside(dir, "a.bmp");
            File.WriteAllBytes(Path.Combine(dir, "a.bmp"), App.SmokeChecks.SolidBmp(6, 3));
            string second = SplashImages.SetAside(dir, "a.bmp");
            File.WriteAllBytes(Path.Combine(dir, "a.bmp"), App.SmokeChecks.SolidBmp(8, 4));
            string third = SplashImages.SetAside(dir, "a.bmp");

            Assert.Equal(".trash", SplashImages.TrashFolderName);
            Assert.Equal(Path.Combine(bin, "a.bmp"), first);
            Assert.Equal(Path.Combine(bin, "a (2).bmp"), second);
            Assert.Equal(Path.Combine(bin, "a (3).bmp"), third);
            Assert.All([first, second, third], p => Assert.True(File.Exists(p)));
            Assert.False(File.Exists(Path.Combine(dir, "a.bmp")));
            Assert.Null(SplashImages.FromDirectory(dir));   // only .trash holds pictures: the folder offers none
            Assert.Throws<FileNotFoundException>(() => SplashImages.SetAside(dir, "gone.bmp"));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void ReadNames_SkipsEverythingOutsideThePrefix_AndNonImages()
    {
        // The test assembly embeds nothing under splash/; the app's set is what Names reads.
        Assert.Empty(SplashImages.ReadNames(typeof(SplashImagesTests).Assembly));
        Assert.Equal(SplashImages.Names, SplashImages.ReadNames(typeof(SplashImages).Assembly));
        Assert.DoesNotContain(typeof(SplashImages).Assembly.GetManifestResourceNames(), n => n.StartsWith(SplashImages.ResourcePrefix, StringComparison.Ordinal) && !ImageFile.IsImagePath(n));
    }

    [Fact]
    public void EveryPicture_Loads_AndReadsToAThumbnail()
    {
        foreach (var name in SplashImages.Names)
        {
            var image = SplashImages.Load(name);

            Assert.NotNull(image);
            Assert.Equal(name, image.Path);
            Assert.True(image.Width > 0 && image.Height > 0, name);
            Assert.True(image.Width <= ImageFile.MaxSide && image.Height <= ImageFile.MaxSide, name);
            var thumbnail = ImageThumbnail.Read(image, 238, 33);
            Assert.NotNull(thumbnail);
            Assert.True(thumbnail.Width <= 238 && thumbnail.Height <= 66, name);
        }
    }

    [Fact]
    public void Pick_IsSeeded_InTheList_AndNullOverNothing()
    {
        string[] names = ["splash/a.png", "splash/b.png", "splash/c.png"];

        var first = SplashImages.Pick(new Random(7), names);
        var again = SplashImages.Pick(new Random(7), names);

        Assert.NotNull(first);
        Assert.Contains(first, names);
        Assert.Equal(first, again);
        Assert.Null(SplashImages.Pick(new Random(7), []));
        // Every picture comes up over enough draws: the pick is over the whole list.
        var seen = Enumerable.Range(0, 200).Select(i => SplashImages.Pick(new Random(i), names)).Distinct().Order().ToArray();
        Assert.Equal(names, seen);
        Assert.Throws<ArgumentNullException>(() => SplashImages.Pick(null!, names));
    }

    [Fact]
    public void Load_AMissingName_IsNull_NeverAThrow()
    {
        Assert.Null(SplashImages.Load("splash/missing.png"));
        Assert.Throws<ArgumentException>(() => SplashImages.Load(""));
        Assert.Throws<ArgumentNullException>(() => SplashImages.Load(null!));
    }

    [Fact]
    public void Source_IsTheNamesAndTheLoader()
    {
        // The screen's seam (2026-09-19): the embedded names over Load.
        var source = SplashImages.Source;

        Assert.Same(SplashImages.Names, source.Names);
        var image = source.Load(source.Names[0]);
        Assert.NotNull(image);
        Assert.Equal(source.Names[0], image.Path);
        Assert.Null(source.Load("splash/missing.png"));
    }

    [Fact]
    public void Next_WrapsBothWays_OneNameIsItself_AnUnknownCurrentIsTheFirst_NothingOverNothing()
    {
        // Left / Right at the empty line (2026-09-19): the neighbour in name order, the ends joined.
        string[] names = ["a", "b", "c"];
        Assert.Equal("c", SplashImages.Next(names, "b", +1));
        Assert.Equal("a", SplashImages.Next(names, "c", +1));
        Assert.Equal("a", SplashImages.Next(names, "b", -1));
        Assert.Equal("c", SplashImages.Next(names, "a", -1));
        Assert.Equal("a", SplashImages.Next(["a"], "a", +1));
        Assert.Equal("a", SplashImages.Next(["a"], "a", -1));
        Assert.Equal("a", SplashImages.Next(names, null, +1));
        Assert.Equal("a", SplashImages.Next(names, "z", -1));
        Assert.Null(SplashImages.Next([], "a", +1));
        Assert.Throws<ArgumentNullException>(() => SplashImages.Next(null!, "a", +1));
    }
}
