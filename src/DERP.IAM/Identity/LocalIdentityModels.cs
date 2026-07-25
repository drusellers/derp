namespace DERP.IAM;

public sealed record CreateLocalUserRequest(
    string UserName,
    string DisplayName,
    string PasswordHash,
    string? Email = null,
    string PasswordHashAlgorithm = "external");
