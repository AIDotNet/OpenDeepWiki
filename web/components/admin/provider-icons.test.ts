import { fireEvent, render } from "@testing-library/react";
import { createElement } from "react";
import { describe, expect, it, vi } from "vitest";
import { getOpenCoworkProviderIconUrl, ProviderIcon } from "./provider-icons";

const theme = vi.hoisted(() => ({ resolvedTheme: "light" }));
vi.mock("next-themes", () => ({ useTheme: () => theme }));

describe("Xindu provider icons", () => {
  it("uses bundled light and dark assets without an external request", () => {
    expect(getOpenCoworkProviderIconUrl("xindu", "light")).toBe(
      "/provider-icons/xindu-color.svg",
    );
    expect(getOpenCoworkProviderIconUrl("xindu", "dark")).toBe(
      "/provider-icons/xindu-mono.svg",
    );
  });

  it("falls back on load failure and retries when the provider or theme changes", () => {
    const { container, rerender } = render(createElement(ProviderIcon, { builtinId: "openai" }));
    fireEvent.error(container.querySelector("img")!);
    expect(container.querySelector("svg")).toBeTruthy();

    rerender(createElement(ProviderIcon, { builtinId: "xindu" }));
    expect(container.querySelector("img")?.getAttribute("src")).toBe("/provider-icons/xindu-color.svg");
    fireEvent.error(container.querySelector("img")!);
    expect(container.querySelector("svg")).toBeTruthy();

    theme.resolvedTheme = "dark";
    rerender(createElement(ProviderIcon, { builtinId: "xindu" }));
    expect(container.querySelector("img")?.getAttribute("src")).toBe("/provider-icons/xindu-mono.svg");
  });
});
