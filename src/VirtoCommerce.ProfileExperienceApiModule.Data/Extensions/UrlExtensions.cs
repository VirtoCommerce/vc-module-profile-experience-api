using System;
using System.Buffers;
using System.Text;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Extensions
{
    public static class UrlExtensions
    {
        public const int MaxUrlSuffixLength = 256;

        private static readonly SearchValues<char> _urlSuffixCharacters =
            SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789/-_.~");

        /// <summary>
        /// Whether the URL suffix is a plain relative path ("/account/reset-password"):
        /// letters, digits, '-', '_', '.', '~' and single '/' separators; no query, fragment, scheme, "//" or "..".
        /// Null or empty is valid (no suffix).
        /// </summary>
        public static bool IsSafeUrlSuffix(this string urlSuffix)
        {
            if (string.IsNullOrEmpty(urlSuffix))
            {
                return true;
            }

            if (urlSuffix.Length > MaxUrlSuffixLength || urlSuffix.Contains("//") || urlSuffix.Contains(".."))
            {
                return false;
            }

            return !urlSuffix.AsSpan().ContainsAnyExcept(_urlSuffixCharacters);
        }

        public static string TrimLastSlash(this string url)
        {
            var result = url.EndsWith("/") ? url[..^1] : url;

            return result;
        }

        /// <summary>
        /// Normalize values like "/reset/" and "reset"
        /// to "/reset"
        /// </summary>
        /// <param name="urlSuffix"></param>
        /// <returns></returns>
        public static string NormalizeUrlSuffix(this string urlSuffix)
        {
            var result = new StringBuilder(urlSuffix);

            if (!string.IsNullOrEmpty(urlSuffix))
            {
                if (!urlSuffix.StartsWith("/"))
                {
                    result.Insert(0, "/");
                }

                if (urlSuffix.EndsWith("/"))
                {
                    result.Remove(result.Length - 1, 1);
                }
            }

            return result.ToString();
        }
    }
}
