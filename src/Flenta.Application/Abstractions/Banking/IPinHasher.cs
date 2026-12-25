namespace Flenta.Application.Abstractions.Banking;

public interface IPinHasher
{
    string Hash(string pin);
    bool Verify(string pin, string stored);
}