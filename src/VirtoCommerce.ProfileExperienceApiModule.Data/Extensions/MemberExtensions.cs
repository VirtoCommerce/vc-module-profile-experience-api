using System;
using GraphQL;
using GraphQL.Builders;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.ProfileExperienceApiModule.Data.Commands;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Extensions
{
    public static class MemberExtensions
    {
        /// <summary>
        /// The largest page a member connection returns: nested connections (contact -> organizations -> contacts) multiply it.
        /// </summary>
        public const int MaxPageSize = 100;

        /// <summary>
        /// The page size of a member connection when the request does not set one.
        /// </summary>
        public const int DefaultPageSize = 20;

        public static T GetSearchMembersQuery<T>(this IResolveConnectionContext context) where T : SearchMembersQueryBase
        {
            int.TryParse(context.After, out var skip);

            var result = AbstractTypeFactory<T>.TryCreateInstance();
            result.Keyword = context.GetArgument<string>("searchPhrase");
            result.Sort = context.GetArgument<string>("sort");
            result.Skip = skip;
            result.Take = Math.Clamp(context.First ?? context.PageSize ?? DefaultPageSize, 0, MaxPageSize);

            return result;
        }
    }
}
