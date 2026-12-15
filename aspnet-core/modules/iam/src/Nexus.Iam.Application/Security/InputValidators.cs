using System.Text.RegularExpressions;

namespace Nexus.Iam.Security;

public class UserCreateInput
{
    public string Username { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;
}

public class AppInput
{
    public string Name { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public string? Description { get; set; }
}

public static class InputValidators
{
    public const int UsernameMinLength = 3;
    public const int UsernameMaxLength = 32;
    public const int DisplayNameMaxLength = 64;
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 128;
    public const int AppNameMaxLength = 64;
    public const int AppCodeMinLength = 2;
    public const int AppCodeMaxLength = 32;
    public const int AppUrlMaxLength = 512;
    public const int AppDescriptionMaxLength = 256;
    public const int KeywordMaxLength = 64;
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    private static readonly Regex UsernamePattern = new(
        "^[A-Za-z0-9][A-Za-z0-9._-]{2,31}\\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex AppCodePattern = new(
        "^[A-Za-z0-9][A-Za-z0-9._-]{1,31}\\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static ValidationResult ValidateUsername(string? username)
    {
        if (string.IsNullOrEmpty(username)
            || username.Length < UsernameMinLength
            || username.Length > UsernameMaxLength
            || !UsernamePattern.IsMatch(username))
        {
            return ValidationResult.Fail(
                "用户名须为 3～32 位并以字母或数字开头，仅允许字母、数字、点、下划线和连字符。");
        }

        return ValidationResult.Success;
    }

    public static ValidationResult ValidateDisplayName(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName)
            || displayName.Length > DisplayNameMaxLength)
        {
            return ValidationResult.Fail("显示名须为 1～64 个字符。");
        }

        return ValidationResult.Success;
    }

    public static ValidationResult ValidatePassword(string? password)
    {
        if (string.IsNullOrEmpty(password)
            || password.Length < PasswordMinLength
            || password.Length > PasswordMaxLength
            || !password.Any(char.IsLetter)
            || !password.Any(char.IsDigit))
        {
            return ValidationResult.Fail("密码须为 8～128 位且至少包含一个字母和一个数字。");
        }

        return ValidationResult.Success;
    }

    public static ValidationResult ValidateUserCreate(UserCreateInput? input)
    {
        if (input is null)
        {
            return ValidationResult.Fail("用户输入不能为空。");
        }

        return ValidationResult.Combine(
            ValidateUsername(input.Username),
            ValidateDisplayName(input.DisplayName),
            ValidatePassword(input.Password));
    }

    public static ValidationResult ValidateAppName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > AppNameMaxLength)
        {
            return ValidationResult.Fail("应用名称须为 1～64 个字符。");
        }

        return ValidationResult.Success;
    }

    public static ValidationResult ValidateAppCode(string? code)
    {
        if (string.IsNullOrEmpty(code)
            || code.Length < AppCodeMinLength
            || code.Length > AppCodeMaxLength
            || !AppCodePattern.IsMatch(code))
        {
            return ValidationResult.Fail(
                "应用编码须为 2～32 位并以字母或数字开头，仅允许字母、数字、点、下划线和连字符。");
        }

        return ValidationResult.Success;
    }

    public static ValidationResult ValidateAppUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Length > AppUrlMaxLength)
        {
            return ValidationResult.Fail("应用地址须为不超过 512 个字符的绝对 http/https URL。");
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return ValidationResult.Fail("应用地址须为合法的绝对 http/https URL。");
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return ValidationResult.Fail("应用地址仅支持 http/https 协议。");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return ValidationResult.Fail("应用地址不能包含用户信息。");
        }

        return ValidationResult.Success;
    }

    public static ValidationResult ValidateAppDescription(string? description)
    {
        if (description is not null && description.Length > AppDescriptionMaxLength)
        {
            return ValidationResult.Fail("应用描述不能超过 256 个字符。");
        }

        return ValidationResult.Success;
    }

    public static ValidationResult ValidateApp(AppInput? input)
    {
        if (input is null)
        {
            return ValidationResult.Fail("应用输入不能为空。");
        }

        return ValidationResult.Combine(
            ValidateAppName(input.Name),
            ValidateAppCode(input.Code),
            ValidateAppUrl(input.Url),
            ValidateAppDescription(input.Description));
    }

    public static ValidationResult ValidatePagination(int? page, int? pageSize)
    {
        var errors = new List<ValidationError>();

        if (page is not null && page < 1)
        {
            errors.Add(new ValidationError("page 须大于等于 1。"));
        }

        if (pageSize is not null && (pageSize < 1 || pageSize > MaxPageSize))
        {
            errors.Add(new ValidationError("pageSize 须在 1～100 之间。"));
        }

        return errors.Count == 0 ? ValidationResult.Success : new ValidationResult(errors);
    }

    public static (int Page, int PageSize) NormalizePagination(int? page, int? pageSize)
    {
        var normalizedPage = page is null || page < 1 ? DefaultPage : page.Value;
        var normalizedPageSize = pageSize is null || pageSize < 1
            ? DefaultPageSize
            : Math.Min(pageSize.Value, MaxPageSize);
        return (normalizedPage, normalizedPageSize);
    }

    public static ValidationResult ValidateKeyword(string? keyword)
    {
        if (keyword is not null && keyword.Length > KeywordMaxLength)
        {
            return ValidationResult.Fail("关键字不能超过 64 个字符。");
        }

        return ValidationResult.Success;
    }
}
