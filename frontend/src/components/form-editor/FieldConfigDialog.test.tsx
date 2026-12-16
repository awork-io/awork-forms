import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type React from 'react';
import { describe, expect, it, vi } from 'vitest';
import '@/i18n';
import { FieldConfigDialog } from './FieldConfigDialog';
import type { AworkIntegrationConfig } from './AworkIntegrationSettings';
import type { FormField } from '@/lib/form-types';

vi.mock('@dnd-kit/core', async () => {
  const actual = await vi.importActual<typeof import('@dnd-kit/core')>('@dnd-kit/core');
  return {
    ...actual,
    DndContext: ({
      children,
      onDragEnd,
    }: {
      children: React.ReactNode;
      onDragEnd: (event: { active: { id: string }; over: { id: string } }) => void;
    }) => (
      <div>
        {children}
        <button
          type="button"
          onClick={() => onDragEnd({ active: { id: 'first-0' }, over: { id: 'second-1' } })}
        >
          Simulate drag
        </button>
      </div>
    ),
  };
});

vi.mock('@dnd-kit/sortable', async () => {
  const actual = await vi.importActual<typeof import('@dnd-kit/sortable')>('@dnd-kit/sortable');
  return {
    ...actual,
    useSortable: () => ({
      attributes: {},
      listeners: {},
      setNodeRef: vi.fn(),
      transform: null,
      transition: undefined,
      isDragging: false,
    }),
  };
});

const emptyAworkConfig: AworkIntegrationConfig = {
  actionType: null,
  projectId: null,
  projectTypeId: null,
  taskListId: null,
  taskStatusId: null,
  typeOfWorkId: null,
  assigneeIds: [],
  isPriority: false,
  skipCreatorAsWatcher: false,
  taskTag: null,
  taskFieldMappings: [],
  projectFieldMappings: [],
};

describe('FieldConfigDialog', () => {
  it('reorders select field options', async () => {
    const user = userEvent.setup();
    const onUpdate = vi.fn();
    const field: FormField = {
      id: 'field-1',
      type: 'select',
      label: 'Selection',
      required: false,
      options: [
        { label: 'First', value: 'first' },
        { label: 'Second', value: 'second' },
        { label: 'Third', value: 'third' },
      ],
    };

    render(
      <FieldConfigDialog
        field={field}
        open
        onOpenChange={vi.fn()}
        onUpdate={onUpdate}
        onDelete={vi.fn()}
        aworkConfig={emptyAworkConfig}
        onAworkConfigChange={vi.fn()}
        aworkCustomFields={[]}
      />
    );

    await user.click(screen.getByRole('button', { name: 'Simulate drag' }));

    expect(onUpdate).toHaveBeenCalledWith('field-1', {
      options: [
        { label: 'Second', value: 'second' },
        { label: 'First', value: 'first' },
        { label: 'Third', value: 'third' },
      ],
    });
  });

  it('lists and maps multiSelect and coloredMultiSelect custom fields', async () => {
    const user = userEvent.setup();
    let currentConfig: AworkIntegrationConfig = {
      ...emptyAworkConfig,
      actionType: 'task',
    };
    const onAworkConfigChange = vi.fn((updater) => {
      currentConfig = typeof updater === 'function' ? updater(currentConfig) : updater;
    });
    const field: FormField = {
      id: 'field-multi',
      type: 'multiselect',
      label: 'Areas',
      required: false,
      options: [
        { label: 'Design', value: 'design' },
        { label: 'Engineering', value: 'engineering' },
      ],
    };

    render(
      <FieldConfigDialog
        field={field}
        open
        onOpenChange={vi.fn()}
        onUpdate={vi.fn()}
        onDelete={vi.fn()}
        aworkConfig={currentConfig}
        onAworkConfigChange={onAworkConfigChange}
        aworkCustomFields={[
          {
            id: 'cf-multi',
            name: 'Areas',
            type: 'multiSelect',
            entity: 'task',
            isRequired: false,
            isArchived: false,
          },
          {
            id: 'cf-colored-multi',
            name: 'Colored Labels',
            type: 'coloredMultiSelect',
            entity: 'task',
            isRequired: false,
            isArchived: false,
          },
        ]}
      />
    );

    await user.click(screen.getByRole('combobox'));

    expect(screen.getByText('Areas')).toBeInTheDocument();
    expect(screen.getByText('multiSelect')).toBeInTheDocument();
    expect(screen.getByText('Colored Labels')).toBeInTheDocument();
    expect(screen.getByText('coloredMultiSelect')).toBeInTheDocument();

    await user.click(screen.getByText('Colored Labels'));

    expect(currentConfig.taskFieldMappings).toEqual([
      {
        formFieldId: 'field-multi',
        aworkField: 'custom:cf-colored-multi',
        aworkFieldLabel: 'Colored Labels',
      },
    ]);
  });
});
