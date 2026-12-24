import { fireEvent, render, screen } from "@testing-library/react";
import { afterAll, beforeAll, describe, expect, it, vi } from "vitest";
import { submitRepository } from "@/lib/repository-api";
import { RepositorySubmitForm } from "./repository-submit-form";

vi.mock("@/hooks/use-translations", () => ({ useTranslations: () => (key: string) => key }));
vi.mock("@/lib/repository-api", () => ({ submitRepository: vi.fn(), fetchGitBranches: vi.fn() }));

function enterGitUrl(value: string) {
  fireEvent.change(screen.getByPlaceholderText("home.repository.gitUrlPlaceholder"), { target: { value } });
}

describe("repository Git import", () => {
  beforeAll(() => {
    vi.stubGlobal("ResizeObserver", class {
      observe() {}
      unobserve() {}
      disconnect() {}
    });
  });
  afterAll(() => vi.unstubAllGlobals());

  it.each(["git@git.example.org:org/repo.git", "file:///org/repo", "https://user@git.example.org/org/repo.git"])(
    "rejects unsupported URL %s before submission",
    (url) => {
      render(<RepositorySubmitForm />);
      enterGitUrl(url);
      fireEvent.click(screen.getByText("home.repository.submit"));
      expect(screen.getByText("home.repository.gitUrlInvalid")).toBeTruthy();
      expect(submitRepository).not.toHaveBeenCalled();
    }
  );

  it("requires HTTPS with credentials and clears them when changing source", () => {
    render(<RepositorySubmitForm />);
    enterGitUrl("http://git.example.org:8080/owner/group/repo.git");
    expect(screen.getByDisplayValue("owner/group")).toBeTruthy();
    expect(screen.getByDisplayValue("repo")).toBeTruthy();
    fireEvent.click(screen.getAllByRole("switch")[1]);
    const account = () => screen.getByPlaceholderText("home.repository.authAccountPlaceholder");
    fireEvent.change(account(), { target: { value: "user" } });
    fireEvent.click(screen.getByText("home.repository.submit"));
    expect(screen.getByText("home.repository.gitUrlInvalid")).toBeTruthy();
    expect(submitRepository).not.toHaveBeenCalled();
    fireEvent.click(screen.getByText("home.repository.sourceTypeArchive"));
    fireEvent.click(screen.getByText("home.repository.sourceTypeGit"));
    expect(account()).toHaveValue("");
  });
});
