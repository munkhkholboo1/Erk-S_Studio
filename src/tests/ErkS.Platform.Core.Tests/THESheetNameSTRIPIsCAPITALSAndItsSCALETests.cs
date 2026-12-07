using ErkS.Platform.Core;

namespace ErkS.Platform.Core.Tests;

public sealed class THESheetNameSTRIPIsCAPITALSAndItsSCALETests
{
    [Fact]
    public void ANameIsWrittenInCapitalsFollowedByItsScaleInSlashes()
    {
        Assert.Equal(
            "АРХИТЕКТУР ОРОН ЗАЙН ТӨЛӨВЛӨЛТ  / Масштаб 1:5000 /",
            SheetNameStripText.Compose("Архитектур орон зайн төлөвлөлт", "1:5000"));
    }

    [Theory]
    [InlineData("M 1:250", "1:250")]
    [InlineData("М1 : 500", "1:500")]
    [InlineData("1:2000", "1:2000")]
    public void THEScaleIsReadWhateverPrefixItCarries(string scaleText, string expected)
    {
        Assert.Equal(expected, SheetNameStripText.Ratio(scaleText));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Масштабгүй")]
    public void ASheetWithoutAScaleShowsItsNameAlone(string? scaleText)
    {
        Assert.Equal(
            "ЗУРГИЙН ЖАГСААЛТ",
            SheetNameStripText.Compose("Зургийн жагсаалт", scaleText));
    }

    [Fact]
    public void MongolianLettersAreCapitalisedToo()
    {
        Assert.Equal("ӨНДӨРЖИЛТ, ҮЕ ШАТ", SheetNameStripText.Compose("өндөржилт, үе шат", null));
    }
}
