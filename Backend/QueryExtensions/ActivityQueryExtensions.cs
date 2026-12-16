using Backend.Controllers.DTOs;
using Backend.Models.Domain;
using Backend.Utils;
using Backend.Utils.DateTime;

namespace Backend.QueryExtensions;

/// <summary>
/// The ActivityQueryExtensions class provides an extension method for filtering a queryable collection of Activity entities based on various criteria specified in a GetActivitiesDTO object. This method allows for dynamic filtering of activities based on whether the requester is a board member, the user's group memberships, and specific filters such as including past or future activities, filtering by year, and checking if activities are open for payment. The Filter method centralizes the logic for applying these filters to an <see cref="IQueryable{Activity}"/>, ensuring that the relevant activities are returned based on the specified criteria while maintaining appropriate access control based on the user's role within the system.
/// </summary>
public static class ActivityQueryExtensions
{
    /// <summary>
    /// Filters a queryable collection of Activity entities based on various criteria specified in a GetActivitiesDTO object. This method allows for dynamic filtering of activities based on whether the requester is a board member, the user's group memberships, and specific filters such as including past or future activities, filtering by year, and checking if activities are open for payment. The Filter method centralizes the logic for applying these filters to an <see cref="IQueryable{Activity}"/>, ensuring that the relevant activities are returned based on the specified criteria while maintaining appropriate access control based on the user's role within the system.
    /// </summary>
    /// <param name="query">The queryable collection of Activity entities to filter.</param>
    /// <param name="dto">The data transfer object containing the filtering criteria.</param>
    /// <param name="isBoard">Indicates whether the requester is a board member.</param>
    /// <param name="userGroupIds">The IDs of the groups to which the user belongs.</param>
    /// <param name="isLoggedIn">Indicates whether the user is logged in.</param>
    /// <returns>The filtered queryable collection of Activity entities.</returns>
    public static IQueryable<Activity> Filter(
        this IQueryable<Activity> query,
        GetActivitiesDTO dto,
        bool isBoard,
        IEnumerable<uint> userGroupIds,
        bool isLoggedIn)
    {
        var now = DateTimeOffset.UtcNow;

        if (!isLoggedIn)
        {
            query = query.Where(a => a.ShowOnWebsite && a.DateTimeEnd >= now);

            return query;
        }

        query = query.Where(a => isBoard
                                || a.ShowInKoala
                                || (a.OrganizerId != null && userGroupIds.Contains(a.OrganizerId.Value) && !a.ShowOnWebsite && !a.ShowInKoala && !a.EnrollOpenDate.HasValue));

        if (!dto.IncludePast)
            query = query.Where(a => a.DateTimeEnd >= now);

        if (!dto.IncludeFuture)
            query = query.Where(a => a.DateTimeStart < now);

        if (dto.Year.HasValue)
        {
            var creationThreshold = YearUtils.GetYearStartUtc(dto.Year.Value, YearUtils.CommitteeCreationDate);
            var nextCreationThreshold = YearUtils.GetYearStartUtc(dto.Year.Value + 1, YearUtils.CommitteeCreationDate);

            query = query.Where(a =>
                a.DateTimeStart >= creationThreshold &&
                a.DateTimeStart < nextCreationThreshold
            );
        }

        if (dto.OpenForPayment.HasValue)
            query = query.Where(a => a.IsOpenForPayment == dto.OpenForPayment.Value);

        if (dto.OnlyWithPaidEnrollments)
            query = query.Where(a => a.Enrollments.Any(e => e.Price > 0 && !e.IsOnWaitingList));

        if (dto.UserId.HasValue)
            query = query.Where(a => a.Enrollments.Any(e => e.MemberId == dto.UserId.Value && !e.IsOnWaitingList));

        // Every search term has to match the name, location or organizing group, in any order ("nova borrel").
        var terms = SearchUtils.Tokenize(dto.Search);
        foreach (var term in terms)
        {
            query = query.Where(a =>
                a.Name.ToLower().Contains(term) ||
                (a.Location != null && a.Location.ToLower().Contains(term)) ||
                (a.Organizer != null && a.Organizer.Name.ToLower().Contains(term))
            );
        }

        return query.OrderBySearchRelevance(terms, newestFirst: false);
    }

    /// <summary>
    /// Orders activities so the best search matches come first: an exact name, then a name that starts with the query,
    /// then a name containing a word that starts with the first search term, then a name containing that term, and
    /// finally activities that only matched on location or organizer. Within each group, and when there are no search
    /// terms, activities are ordered by start date.
    /// </summary>
    /// <param name="query">The queryable collection of Activity entities to order.</param>
    /// <param name="terms">The search terms, as returned by <see cref="SearchUtils.Tokenize"/>.</param>
    /// <param name="newestFirst">Whether to order by start date descending instead of ascending.</param>
    /// <returns>The ordered queryable collection of Activity entities.</returns>
    private static IOrderedQueryable<Activity> OrderBySearchRelevance(
        this IQueryable<Activity> query,
        IReadOnlyList<string> terms,
        bool newestFirst)
    {
        IOrderedQueryable<Activity> ordered;

        if (terms.Count == 0)
        {
            ordered = newestFirst ? query.OrderByDescending(a => a.DateTimeStart) : query.OrderBy(a => a.DateTimeStart);
            return ordered;
        }

        var search = string.Join(' ', terms);
        var first = terms[0];
        var firstAsWord = " " + first;

        ordered = query.OrderBy(a =>
            a.Name.ToLower() == search ? 0
            : a.Name.ToLower().StartsWith(search) ? 1
            : (" " + a.Name.ToLower()).Contains(firstAsWord) ? 2
            : a.Name.ToLower().Contains(first) ? 3
            : 4);

        return newestFirst ? ordered.ThenByDescending(a => a.DateTimeStart) : ordered.ThenBy(a => a.DateTimeStart);
    }

    /// <summary>
    /// Applies pagination to a queryable collection of Activity entities based on the page number and page size specified in a GetActivitiesDTO object.
    /// </summary>
    /// <param name="query">The queryable collection of Activity entities to paginate.</param>
    /// <param name="dto">The data transfer object containing pagination settings.</param>
    /// <returns>The paginated queryable collection of Activity entities.</returns>
    public static IQueryable<Activity> ApplyPaging(
        this IQueryable<Activity> query,
        GetActivitiesDTO dto)
    {
        if (!dto.Page.HasValue && !dto.PageSize.HasValue)
            return query;

        int pageSize = dto.PageSize.HasValue && dto.PageSize.Value > 0 ? dto.PageSize.Value : 50;
        int skip = (dto.Page.HasValue && dto.Page.Value > 0 ? dto.Page.Value - 1 : 0) * pageSize;

        return query
            .OrderBySearchRelevance(SearchUtils.Tokenize(dto.Search), newestFirst: true)
            .Skip(skip)
            .Take(pageSize);
    }
}
