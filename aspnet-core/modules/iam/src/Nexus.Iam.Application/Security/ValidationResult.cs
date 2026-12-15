namespace Nexus.Iam.Security;

public sealed class ValidationError
{
    public ValidationError(string message)
    {
        Message = message;
    }

    public string Message { get; }
}

public sealed class ValidationResult
{
    public static readonly ValidationResult Success = new(Array.Empty<ValidationError>());

    public ValidationResult(IReadOnlyList<ValidationError> errors)
    {
        Errors = errors;
    }

    public bool IsValid => Errors.Count == 0;

    public IReadOnlyList<ValidationError> Errors { get; }

    public static ValidationResult Fail(string message)
    {
        return new ValidationResult(new[] { new ValidationError(message) });
    }

    public static ValidationResult Fail(IEnumerable<string> messages)
    {
        return new ValidationResult(
            messages.Select(message => new ValidationError(message)).ToArray());
    }

    public static ValidationResult Combine(params ValidationResult[] results)
    {
        var errors = new List<ValidationError>();
        foreach (var result in results)
        {
            if (result is null)
            {
                continue;
            }

            errors.AddRange(result.Errors);
        }

        return errors.Count == 0 ? Success : new ValidationResult(errors);
    }
}
