using System.Security;


namespace HuherkoRemote.Security.PasswordCreation
{
    public interface IPasswordConstraint
    {
        string ConstraintHint { get; }

        bool Validate(SecureString password);
    }
}