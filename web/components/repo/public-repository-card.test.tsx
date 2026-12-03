import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { PublicRepositoryCard } from "./public-repository-card";
import type { RepositoryItemResponse } from "@/types/repository";

vi.mock("@/hooks/use-translations", () => ({
  useTranslations: () => (key: string) => key,
}));

vi.mock("@/contexts/auth-context", () => ({
  useAuth: () => ({ user: null }),
}));

const sampleRepo: RepositoryItemResponse = {
  id: "repo-1",
  orgName: "AIDotNet",
  repoName: "OpenDeepWiki",
  gitUrl: "https://github.com/AIDotNet/OpenDeepWiki.git",
  sourceType: 0,
  sourceTypeName: "Git",
  sourceLocation: "https://github.com/AIDotNet/OpenDeepWiki.git",
  status: 2,
  statusName: "Completed",
  isPublic: true,
  generateSkill: false,
  hasPassword: false,
  createdAt: "2026-01-15T00:00:00Z",
  starCount: 3200,
  forkCount: 410,
  primaryLanguage: "C#",
};

describe("PublicRepositoryCard", () => {
  it("renders accessible article structure with primary language, metrics, and wiki link", () => {
    render(<PublicRepositoryCard repository={sampleRepo} />);

    expect(screen.getByRole("article")).toBeInTheDocument();
    const link = screen.getByRole("link", { name: "OpenDeepWiki" });
    expect(link).toHaveAttribute("href", "/AIDotNet/OpenDeepWiki");
    expect(screen.getByText("AIDotNet")).toBeInTheDocument();
    expect(screen.getByText("C#")).toBeInTheDocument();
    expect(screen.getByText("3,200")).toBeInTheDocument();
    expect(screen.getByText("410")).toBeInTheDocument();
    expect(screen.getByText("github.com/AIDotNet/OpenDeepWiki")).toBeInTheDocument();
  });
});
