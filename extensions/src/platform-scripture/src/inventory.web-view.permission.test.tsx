// @vitest-environment jsdom
import '@testing-library/jest-dom';
import type { WebViewProps } from '@papi/core';
import { render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

const { permission, projectSettings, permissionReads, ITEMS } = vi.hoisted(() => {
  // The project settings that have arrived, by name. One that hasn't reads the web view's default.
  const settings: Record<string, unknown> = {};
  // The project each permission read subscribed to
  const reads: (string | undefined)[] = [];
  return {
    permissionReads: reads,
    // What the CanUserChangeInventoryStatus subscription has delivered so far. `undefined` while
    // it loads, when the hook returns the default the web view passes it.
    permission: { value: undefined as unknown, isLoading: false },
    projectSettings: settings,
    // Stable, as the real hook's state is: the web view resets its occurrences on every new list
    ITEMS: [{ key: 'a', count: 2 }],
  };
});

const READ_ONLY_KEY = '%webView_inventory_status_readOnly%';
const NOT_EDITABLE_KEY = '%webView_inventory_status_projectNotEditable%';

vi.mock('@papi/frontend', () => ({
  default: {},
  logger: { warn: vi.fn(), error: vi.fn(), debug: vi.fn() },
  network: { getNetworkEvent: vi.fn(() => () => () => {}) },
}));

vi.mock('@papi/frontend/react', () => ({
  useLocalizedStrings: (keys: string[]) => [Object.fromEntries(keys.map((key) => [key, key]))],
  useProjectData: (projectInterface: string, projectId: string | undefined) =>
    projectInterface === 'platformScripture.scriptureEditPermissions'
      ? {
          CanUserChangeInventoryStatus: (_selector: undefined, defaultValue: boolean) => {
            permissionReads.push(projectId);
            return [permission.value ?? defaultValue, vi.fn(), permission.isLoading];
          },
        }
      : { MarkerNames: () => [[], vi.fn()] },
  useProjectSetting: (_projectId: string | undefined, key: string, defaultValue: unknown) => [
    key in projectSettings ? projectSettings[key] : defaultValue,
    vi.fn(),
  ],
  useLocalizedProjectTitle: vi.fn(),
  useData: () => ({ LocalizedStrings: () => [{}, vi.fn(), false] }),
}));

vi.mock('./hooks/use-inventory', () => ({
  useInventory: () => ({
    inventoryItems: ITEMS,
    isLoading: false,
    error: undefined,
    getItemOccurrences: vi.fn(),
    cleanup: vi.fn(async () => {}),
    reload: vi.fn(),
  }),
}));

function inventory(webViewType = 'platformScripture.characterInventory') {
  // Import after the mocks: the web view assigns itself to global.webViewComponent
  const InventoryWebView = global.webViewComponent;
  return (
    <InventoryWebView
      {
        // The literal supplies only the props the web view reads
        // eslint-disable-next-line no-type-assertion/no-type-assertion
        ...({
          projectId: 'P1',
          useWebViewState: (key: string, defaultValue: unknown) => [
            key === 'webViewType' ? webViewType : defaultValue,
            vi.fn(),
          ],
          useWebViewScrollGroupScrRef: () => [{ book: 'GEN', chapterNum: 1, verseNum: 1 }, vi.fn()],
          updateWebViewDefinition: vi.fn(),
        } as unknown as WebViewProps)
      }
    />
  );
}

/** The Approve, Flag and Unknown buttons of the table's one item */
function statusButtons() {
  return screen.getAllByRole('radio').filter((button) => Boolean(button.closest('tbody')));
}

describe('inventory web view by who may change a status', () => {
  beforeEach(async () => {
    permission.value = undefined;
    permission.isLoading = false;
    permissionReads.length = 0;
    Object.keys(projectSettings).forEach((key) => delete projectSettings[key]);
    projectSettings['platform.isEditable'] = true;
    projectSettings['platformScripture.paratextProjectType'] = 'Standard';
    await import('./inventory.web-view');
  });

  // canUserChangeInventoryStatus is true for an Administrator or a Translator
  it('lets the user change a status when the read says they may', () => {
    permission.value = true;
    render(inventory());

    expect(statusButtons()).toHaveLength(3);
    statusButtons().forEach((button) => expect(button).toBeEnabled());
    expect(screen.queryByLabelText(READ_ONLY_KEY)).not.toBeInTheDocument();
  });

  // canUserChangeInventoryStatus is false for a Consultant or an Observer
  it('shows the statuses read-only, saying why, when the read says they may not', () => {
    permission.value = false;
    render(inventory());

    expect(statusButtons()).toHaveLength(3);
    statusButtons().forEach((button) => expect(button).toBeDisabled());
    expect(screen.getByLabelText(READ_ONLY_KEY)).toBeInTheDocument();
  });

  it('shows the statuses read-only while the read loads', () => {
    permission.isLoading = true;
    render(inventory());

    statusButtons().forEach((button) => expect(button).toBeDisabled());
  });

  it('shows the statuses read-only when the read fails', () => {
    permission.value = { message: 'The permissions could not be read', platformErrorVersion: 1 };
    render(inventory());

    statusButtons().forEach((button) => expect(button).toBeDisabled());
  });

  it('follows a change of the read without reopening', () => {
    permission.value = true;
    const { rerender } = render(inventory());
    statusButtons().forEach((button) => expect(button).toBeEnabled());

    permission.value = false;
    rerender(inventory());
    statusButtons().forEach((button) => expect(button).toBeDisabled());

    permission.value = true;
    rerender(inventory());
    statusButtons().forEach((button) => expect(button).toBeEnabled());
  });

  it('shows the statuses read-only, saying why, in a project that is not editable', () => {
    permission.value = true;
    projectSettings['platform.isEditable'] = false;
    render(inventory());

    statusButtons().forEach((button) => expect(button).toBeDisabled());
    expect(screen.getByLabelText(NOT_EDITABLE_KEY)).toBeInTheDocument();
  });

  it('lets the user change a status in a transliteration made with an encoder, editable or not', () => {
    permission.value = true;
    projectSettings['platform.isEditable'] = false;
    projectSettings['platformScripture.paratextProjectType'] = 'TransliterationWithEncoder';
    render(inventory());

    statusButtons().forEach((button) => expect(button).toBeEnabled());
  });

  it('shows the statuses read-only while whether the project is editable loads', () => {
    permission.value = true;
    delete projectSettings['platform.isEditable'];
    render(inventory());

    statusButtons().forEach((button) => expect(button).toBeDisabled());
  });

  it('gives the role as the reason when the project is editable but the user may not change a status', () => {
    permission.value = false;
    render(inventory());

    expect(screen.getByLabelText(READ_ONLY_KEY)).toBeInTheDocument();
    expect(screen.queryByLabelText(NOT_EDITABLE_KEY)).not.toBeInTheDocument();
  });

  it('reads no permission for the markers inventory, which has no statuses', () => {
    render(inventory('platformScripture.markersInventory'));

    expect(permissionReads.filter((projectId) => projectId === 'P1')).toEqual([]);
  });
});
