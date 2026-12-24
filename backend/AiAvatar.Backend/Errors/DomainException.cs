// This file defines expected application/domain failures so endpoints do not depend on transport- or framework-specific exception types.
namespace AiAvatar.Backend.Errors;

// Modern C# 12 (.net 8) allows for primary constructors, which can be used to simplify exception class definitions.
// Because these exceptions are low-frequency and meant to bubble up to IExceptionHandler centrally, 
// they don't need to use the record + union types introduced in C# 15 (.NET 11).

// Base class for all domain exceptions.
public abstract class DomainException(string message, Exception? innerException = null) : Exception(message, innerException);

// Base class for exceptions related to local dependencies (e.g., database, cache, etc.).
// Return a public message to the client and a diagnostic message for logging purposes.
public abstract class LocalDependencyException(
    string dependencyName,
    string publicMessage,
    string diagnosticMessage,
    Exception? innerException = null)
    : DomainException(diagnosticMessage, innerException)
{
    public string DependencyName { get; } = dependencyName;
    public string PublicMessage { get; } = publicMessage;
}

// Exception indicating that a local dependency is unavailable. (503 Service Unavailable)
public sealed class LocalDependencyUnavailableException(
    string dependencyName,
    string publicMessage,
    string diagnosticMessage,
    Exception? innerException = null)
    : LocalDependencyException(dependencyName, publicMessage, diagnosticMessage, innerException);

// Exception indicating that a local dependency has timed out. (504 Gateway Timeout)
public sealed class LocalDependencyTimeoutException(
    string dependencyName,
    string publicMessage,
    string diagnosticMessage,
    Exception? innerException = null)
    : LocalDependencyException(dependencyName, publicMessage, diagnosticMessage, innerException);
