using MediatR;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Auth.DataExport;

public sealed record DataExportCommand(UserAccountId AccountId) : IRequest<DataExportResponse>;
