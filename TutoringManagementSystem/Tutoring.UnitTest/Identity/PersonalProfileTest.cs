using Tutoring.Domain.Identity;

namespace Tutoring.UnitTest.Identity;

public class PersonalProfileTest
{
    [Fact]
    public void Create_WithValidUserName_ShouldSucceed()
    {
        var profile = new PersonalProfile("john.doe");

        Assert.Equal("john.doe", profile.UserName);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    public void Create_WithInvalidUserName_ShouldThrow(string userName)
    {
        Assert.Throws<ArgumentException>(() => new PersonalProfile(userName));
    }
}
