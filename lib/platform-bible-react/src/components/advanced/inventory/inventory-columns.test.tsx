// @vitest-environment jsdom
import { fireEvent, render, screen } from '@testing-library/react';
import '@testing-library/jest-dom';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { installNoopResizeObserver } from '@/test-utils/resize-observer.util';
import { Inventory } from './inventory.component';
import { inventoryItemColumn, inventoryStatusColumn } from './inventory-columns';

const ITEMS = [{ key: 'a', count: 2 }];

// The tooltip measures its trigger
beforeAll(() => {
  installNoopResizeObserver();
});

function renderInventory(readOnlyReason?: string) {
  const onApprovedItemsChange = vi.fn();
  const onUnapprovedItemsChange = vi.fn();
  render(
    <Inventory
      inventoryItems={ITEMS}
      setVerseRef={vi.fn()}
      localizedStrings={{}}
      approvedItems={['a']}
      unapprovedItems={[]}
      scope="chapter"
      onScopeChange={vi.fn()}
      columns={[
        inventoryItemColumn('Item'),
        inventoryStatusColumn(
          'Status',
          ['a'],
          onApprovedItemsChange,
          [],
          onUnapprovedItemsChange,
          readOnlyReason,
        ),
      ]}
    />,
  );
  const statusButtons = screen
    .getAllByRole('radio')
    .filter((button) => Boolean(button.closest('tbody')));
  return { statusButtons, onApprovedItemsChange, onUnapprovedItemsChange };
}

describe('inventoryStatusColumn', () => {
  it('lets the user change a status when it is not read-only', () => {
    const { statusButtons, onApprovedItemsChange, onUnapprovedItemsChange } = renderInventory();

    expect(statusButtons).toHaveLength(3);
    statusButtons.forEach((button) => expect(button).toBeEnabled());
    fireEvent.click(statusButtons[1]);
    expect(onApprovedItemsChange).toHaveBeenCalledWith([]);
    expect(onUnapprovedItemsChange).toHaveBeenCalledWith(['a']);
  });

  it('shows the status but disables every status button when read-only', () => {
    const { statusButtons, onApprovedItemsChange, onUnapprovedItemsChange } = renderInventory(
      'Only administrators and translators can change a status',
    );

    expect(statusButtons).toHaveLength(3);
    statusButtons.forEach((button) => expect(button).toBeDisabled());
    expect(statusButtons[0]).toHaveAttribute('data-state', 'on');
    fireEvent.click(statusButtons[1]);
    fireEvent.click(statusButtons[2]);
    expect(onApprovedItemsChange).not.toHaveBeenCalled();
    expect(onUnapprovedItemsChange).not.toHaveBeenCalled();
  });

  it('says why the status cannot be changed when read-only', async () => {
    renderInventory('Only administrators and translators can change a status');

    fireEvent.focus(
      screen.getByLabelText('Only administrators and translators can change a status'),
    );

    expect(
      await screen.findAllByText('Only administrators and translators can change a status'),
    ).not.toHaveLength(0);
  });
});
