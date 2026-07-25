namespace DERP.IAM;

public static class IamDataDefaults
{
    /// <summary>
    /// PostgreSQL schema used by the IAM module.
    /// </summary>
    public const string Schema = "IAM";

    public const int UserNameMaxLength = 200;
    public const int DisplayNameMaxLength = 300;
    public const int EmailMaxLength = 320;
    public const int IdentityProviderMaxLength = 100;
    public const int IdentitySubjectMaxLength = 500;
    public const int PasswordHashMaxLength = 1000;
    public const int PasswordHashAlgorithmMaxLength = 100;
}
