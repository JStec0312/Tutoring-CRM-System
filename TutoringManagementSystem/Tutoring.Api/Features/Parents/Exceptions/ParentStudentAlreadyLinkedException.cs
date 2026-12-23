using Tutoring.Api.Features.Common.Exceptions;

namespace Tutoring.Api.Features.Parents.Exceptions;

public sealed class ParentStudentAlreadyLinkedException() : ConflictException("Parents.AlreadyLinked", "This student is already connected with this parent.");
