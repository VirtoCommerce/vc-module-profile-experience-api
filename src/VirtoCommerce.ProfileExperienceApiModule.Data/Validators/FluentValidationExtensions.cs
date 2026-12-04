using System;
using System.Text;
using System.Text.RegularExpressions;
using FluentValidation;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Validators
{
    public static class FluentValidationExtensions
    {
        private static readonly TimeSpan _namePatternTimeout = TimeSpan.FromMilliseconds(250);

        private static readonly string[] _unsafeSchemes = ["javascript:", "vbscript:", "data:text/html"];

        /// <summary>
        /// Rejects strings containing HTML/XML-like tags, including an unclosed tag such as "&lt;img src=x onerror=...".
        /// Returns valid for null/empty strings (chain with NotNull/NotEmpty separately).
        /// </summary>
        public static IRuleBuilderOptions<T, string> NoHtmlTags<T>(this IRuleBuilder<T, string> ruleBuilder)
        {
            return ruleBuilder
                .Must(value => string.IsNullOrEmpty(value) || !ContainsHtmlTag(value))
                .WithMessage("'{PropertyName}' must not contain HTML tags.")
                .WithErrorCode(ModuleConstants.ValidationErrorCodes.HtmlTagsNotAllowed);
        }

        /// <summary>
        /// Rejects strings containing HTML tags, javascript:, vbscript:, or data:text/html protocols (whitespace inside the scheme is ignored).
        /// Returns valid for null/empty strings.
        /// </summary>
        public static IRuleBuilderOptions<T, string> NoScriptInjection<T>(this IRuleBuilder<T, string> ruleBuilder)
        {
            return ruleBuilder
                .Must(value => string.IsNullOrEmpty(value) || !(ContainsHtmlTag(value) || ContainsUnsafeScheme(value)))
                .WithMessage("'{PropertyName}' contains potentially unsafe content.")
                .WithErrorCode(ModuleConstants.ValidationErrorCodes.UnsafeContent);
        }

        /// <summary>
        /// Validates that the string matches the given allow-list regex pattern.
        /// Returns valid for null/empty strings (chain with NotNull/NotEmpty separately).
        /// The pattern comes from configuration, so a match that takes too long is treated as invalid.
        /// </summary>
        public static IRuleBuilderOptions<T, string> MatchesNamePattern<T>(this IRuleBuilder<T, string> ruleBuilder, string pattern)
        {
            return ruleBuilder
                .Must(value => string.IsNullOrEmpty(value) || IsMatch(value, pattern))
                .WithMessage("'{PropertyName}' contains invalid characters.")
                .WithErrorCode(ModuleConstants.ValidationErrorCodes.InvalidCharacters);
        }

        /// <summary>
        /// Linear-time check, safe on unbounded input (the former &lt;[^&gt;]*&gt; regex was quadratic on strings of '&lt;').
        /// A tag is a '&lt;' followed later by '&gt;', or a '&lt;' that starts a tag name, end tag, comment or declaration.
        /// </summary>
        public static bool ContainsHtmlTag(string value)
        {
            var open = value.IndexOf('<');
            if (open < 0)
            {
                return false;
            }

            if (value.IndexOf('>', open + 1) >= 0)
            {
                return true;
            }

            for (var i = open; i >= 0 && i < value.Length - 1; i = value.IndexOf('<', i + 1))
            {
                var next = value[i + 1];
                if (char.IsAsciiLetter(next) || next is '/' or '!' or '?')
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether the value is an absolute http(s) URL or a relative URL (no other scheme).
        /// </summary>
        public static bool IsHttpOrRelativeUrl(this string value)
        {
            // A URL has a scheme when ':' comes before any '/', '?' or '#'
            var schemeEnd = value.IndexOf(':');
            var pathStart = value.IndexOfAny(['/', '?', '#']);
            var hasScheme = schemeEnd >= 0 && (pathStart < 0 || schemeEnd < pathStart);

            if (!hasScheme)
            {
                return true;
            }

            return Uri.TryCreate(value, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        private static bool ContainsUnsafeScheme(string value)
        {
            // Browsers ignore whitespace and control characters inside a URL scheme ("java\tscript:")
            var compact = new StringBuilder(value.Length);
            foreach (var c in value)
            {
                if (!char.IsWhiteSpace(c) && !char.IsControl(c))
                {
                    compact.Append(c);
                }
            }

            var text = compact.ToString();
            foreach (var scheme in _unsafeSchemes)
            {
                if (text.Contains(scheme, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsMatch(string value, string pattern)
        {
            try
            {
                return Regex.IsMatch(value, pattern, RegexOptions.None, _namePatternTimeout);
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        }
    }
}
