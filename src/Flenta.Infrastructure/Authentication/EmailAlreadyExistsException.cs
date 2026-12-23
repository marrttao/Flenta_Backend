namespace Flenta.Infrastructure.Authentication;

internal sealed class EmailAlreadyExistsException : Exception
{
    public EmailAlreadyExistsException() : base("User with this email already exists.") { }
}