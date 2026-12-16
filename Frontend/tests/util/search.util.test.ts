import { describe, expect, it } from "vitest";
import {
  matchesSearch,
  normalizeForSearch,
  tokenizeSearch,
} from "~/util/search.util";

describe("normalizeForSearch", () => {
  it("lowercases and removes accents", () => {
    expect(normalizeForSearch("René Ölçer")).toBe("rene olcer");
  });
});

describe("tokenizeSearch", () => {
  it("splits on whitespace and commas and removes duplicates", () => {
    expect(tokenizeSearch("  Jansen,  JAN jan ")).toEqual(["jansen", "jan"]);
  });

  it("returns no terms for an empty query", () => {
    expect(tokenizeSearch("   ")).toEqual([]);
  });
});

describe("matchesSearch", () => {
  it("matches everything for an empty query", () => {
    expect(matchesSearch("", ["anything"])).toBe(true);
  });

  it("matches terms in any order across fields", () => {
    expect(
      matchesSearch("committee nova", ["NOVA-commissie", "Committee"]),
    ).toBe(true);
  });

  it("requires every term to match", () => {
    expect(matchesSearch("nova dispuut", ["NOVA-commissie", "Committee"])).toBe(
      false,
    );
  });

  it("ignores accents and case", () => {
    expect(matchesSearch("cafe", ["Café Commissie"])).toBe(true);
  });

  it("ignores empty fields", () => {
    expect(matchesSearch("nova", [null, undefined, "NOVA"])).toBe(true);
  });
});
