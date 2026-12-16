using Tutoring.Domain.Common;

namespace Tutoring.Domain.Identity;

public sealed record PersonalProfile
{
    private PersonalProfile()
    {
    }

    public PersonalProfile(string userName)
    {
        UserName = Guard.NotBlank(userName, nameof(userName));
    }

    public string UserName { get; private set; } = null!;
}
