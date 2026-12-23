using System.ComponentModel.DataAnnotations;

namespace Tutoring.Api.Features.Auth.RegisterWithGoogle;

public sealed record RegisterWithGoogleRequest(
    [Required, StringLength(64, MinimumLength = 64)] string ContinuationToken,
    [Required, RegularExpression("^(Tutor|Student|Parent)$")] string Role,
    [Required, StringLength(100)] string UserName,
    bool UseNativeSession = false);
