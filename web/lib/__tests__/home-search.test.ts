import { describe, expect, it } from "vitest";
import {
  formatRepositoryLocation,
  getOrgInitials,
  matchesRepositoryKeyword,
  parseRepoSearchTarget,
  selectFeaturedRepositories,
} from "../home-search";
import type { RepositoryItemResponse } from "@/types/repository";

function makeRepo(overrides: Partial<RepositoryItemResponse> = {}): RepositoryItemResponse {
  return {
    id: "repo-1",
    orgName: "openai",
    repoName: "codex",
    gitUrl: "https://github.com/openai/codex.git",
    sourceType: 0,
    sourceTypeName: "Git",
    sourceLocation: "https://github.com/openai/codex.git",
    status: 2,
    statusName: "Completed",
    isPublic: true,
    generateSkill: false,
    hasPassword: false,
    createdAt: "2026-01-10T00:00:00Z",
    starCount: 1200,
    forkCount: 150,
    primaryLanguage: "TypeScript",
    ...overrides,
  };
}

describe("parseRepoSearchTarget", () => {
  it("parses HTTPS GitHub URLs with optional .git and subpaths", () => {
    expect(parseRepoSearchTarget("https://github.com/vercel/next.js.git")).toEqual({
      owner: "vercel",
      repo: "next.js",
      path: "/vercel/next.js",
      displayLabel: "vercel/next.js",
    });

    expect(parseRepoSearchTarget("https://github.com/AIDotNet/OpenDeepWiki/tree/main")).toEqual({
      owner: "AIDotNet",
      repo: "OpenDeepWiki",
      path: "/AIDotNet/OpenDeepWiki",
      displayLabel: "AIDotNet/OpenDeepWiki",
    });
  });

  it("parses SSH git URLs and direct owner/repo slugs", () => {
    expect(parseRepoSearchTarget("git@github.com:facebook/react.git")).toEqual({
      owner: "facebook",
      repo: "react",
      path: "/facebook/react",
      displayLabel: "facebook/react",
    });

    expect(parseRepoSearchTarget("facebook/react")).toEqual({
      owner: "facebook",
      repo: "react",
      path: "/facebook/react",
      displayLabel: "facebook/react",
    });
  });

  it("returns null for plain keyword searches or invalid input", () => {
    expect(parseRepoSearchTarget("react")).toBeNull();
    expect(parseRepoSearchTarget("ai wiki search")).toBeNull();
    expect(parseRepoSearchTarget("")).toBeNull();
  });
});

describe("matchesRepositoryKeyword", () => {
  const repo = makeRepo();

  it("matches by org, repo, language, and pasted Git URL", () => {
    expect(matchesRepositoryKeyword(repo, "openai")).toBe(true);
    expect(matchesRepositoryKeyword(repo, "codex")).toBe(true);
    expect(matchesRepositoryKeyword(repo, "TypeScript")).toBe(true);
    expect(matchesRepositoryKeyword(repo, "https://github.com/openai/codex")).toBe(true);
    expect(matchesRepositoryKeyword(repo, "nonexistent")).toBe(false);
  });
});

describe("formatRepositoryLocation & getOrgInitials", () => {
  it("strips protocol and .git suffix cleanly", () => {
    expect(formatRepositoryLocation("https://github.com/AIDotNet/OpenDeepWiki.git")).toBe(
      "github.com/AIDotNet/OpenDeepWiki"
    );
  });

  it("builds deterministic 2-character org monograms", () => {
    expect(getOrgInitials("open-deep-wiki")).toBe("OD");
    expect(getOrgInitials("vercel")).toBe("VE");
  });
});

describe("selectFeaturedRepositories", () => {
  it("prefers completed repositories ordered by star count descending", () => {
    const repos = [
      makeRepo({ id: "1", starCount: 50, statusName: "Completed" }),
      makeRepo({ id: "2", starCount: 9999, statusName: "Processing" }),
      makeRepo({ id: "3", starCount: 400, statusName: "Completed" }),
      makeRepo({ id: "4", starCount: 250, statusName: "Completed" }),
    ];

    expect(selectFeaturedRepositories(repos, 3).map((r) => r.id)).toEqual(["3", "4", "1"]);
  });
});
