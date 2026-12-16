/**
 * Normalizes text for searching: lowercase and without accents, so "rene" matches "René".
 *
 * @param value - The text to normalize.
 * @returns The normalized text.
 */
export const normalizeForSearch = (value: string): string =>
  value
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase();

/**
 * Splits a search query into normalized terms, the same way the backend does for members and activities.
 *
 * @param query - The search query as typed by the user.
 * @returns The distinct terms of the query; empty when there is nothing to search for.
 */
export const tokenizeSearch = (query: string): string[] => [
  ...new Set(
    normalizeForSearch(query)
      .split(/[\s,;]+/)
      .filter((term) => term.length > 0),
  ),
];

/**
 * Checks whether every term of a search query occurs in at least one of the given fields, in any order.
 * An empty query matches everything.
 *
 * @param query - The search query as typed by the user.
 * @param fields - The values to search in; null and undefined values are ignored.
 * @returns Whether the fields match the query.
 */
export const matchesSearch = (
  query: string,
  fields: (string | null | undefined)[],
): boolean => {
  const terms = tokenizeSearch(query);
  if (terms.length === 0) return true;

  const haystacks = fields
    .filter((field): field is string => !!field)
    .map(normalizeForSearch);

  return terms.every((term) =>
    haystacks.some((haystack) => haystack.includes(term)),
  );
};
