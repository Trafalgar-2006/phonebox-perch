using PhoneBox.Agent;
using Xunit;

public class WeatherFollowTests
{
    [Fact]
    public void ThePlaceIsTheTownFirstThenTheWiderArea()
    {
        Assert.Equal("Guntur", WeatherFollow.PlaceName("""{"address":{"city":"Guntur","state":"Andhra Pradesh"}}"""));
        Assert.Equal("Mangalagiri", WeatherFollow.PlaceName("""{"address":{"town":"Mangalagiri","county":"Guntur"}}"""));
        Assert.Equal("Andhra Pradesh", WeatherFollow.PlaceName("""{"address":{"city":"","state":"Andhra Pradesh"}}"""));
        Assert.Null(WeatherFollow.PlaceName("""{"error":"Unable to geocode"}"""));
    }

    [Fact]
    public void BengaluruToGunturIsAMoveAndAFewHundredMetresIsNot()
    {
        Assert.InRange(WeatherFollow.Km(12.97, 77.59, 16.31, 80.42), 450, 500);
        Assert.True(WeatherFollow.Km(16.31, 80.42, 16.312, 80.423) < 1);
    }
}
