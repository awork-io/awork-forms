import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { SubmissionsPage } from './SubmissionsPage';

const mocks = vi.hoisted(() => ({
  getSubmissions: vi.fn(),
  getForms: vi.fn(),
  getForm: vi.fn(),
  getFormSubmissions: vi.fn(),
  retrySubmission: vi.fn(),
  toast: vi.fn(),
  t: vi.fn((key: string) => key),
  i18n: { resolvedLanguage: 'de', language: 'de' },
}));

vi.mock('@/lib/api', () => ({
  api: {
    getSubmissions: mocks.getSubmissions,
    getForms: mocks.getForms,
    getForm: mocks.getForm,
    getFormSubmissions: mocks.getFormSubmissions,
    retrySubmission: mocks.retrySubmission,
  },
}));

vi.mock('@/hooks/use-toast', () => ({
  useToast: () => ({ toast: mocks.toast }),
}));

vi.mock('@/contexts/AuthContext', () => ({
  useAuth: () => ({ user: { workspaceUrl: 'https://test.awork.com' } }),
}));

vi.mock('react-i18next', () => ({
  useTranslation: () => ({
    t: mocks.t,
    i18n: mocks.i18n,
  }),
}));

const fieldsJson = JSON.stringify([
  {
    id: 'field-art',
    type: 'select',
    label: 'Art',
    required: true,
    options: [
      { label: 'Störung', value: 'option1' },
      { label: 'Anfrage', value: 'option2' },
    ],
  },
  {
    id: 'field-count',
    type: 'number',
    label: 'Anzahl',
    required: false,
  },
]);

const submission = {
  id: 10,
  formId: 42,
  formName: 'Mein erstes Formular',
  dataJson: JSON.stringify({
    'field-art': 'option1',
    'field-count': 23,
  }),
  status: 'completed' as const,
  createdAt: '2026-12-09T10:01:00Z',
  updatedAt: '2026-12-09T10:01:00Z',
};

describe('SubmissionsPage option label display', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.getSubmissions.mockResolvedValue([submission]);
    mocks.getForms.mockResolvedValue([
      {
        id: 42,
        publicId: 'form-42',
        name: 'Mein erstes Formular',
        fieldsJson,
        isSharedWithWorkspace: true,
        isActive: true,
        createdAt: '2026-12-09T09:00:00Z',
        updatedAt: '2026-12-09T09:00:00Z',
        submissionCount: 1,
        fieldCount: 2,
      },
    ]);
    mocks.getForm.mockResolvedValue({
      id: 42,
      publicId: 'form-42',
      name: 'Mein erstes Formular',
      fieldsJson,
      isSharedWithWorkspace: true,
      isActive: true,
      createdAt: '2026-12-09T09:00:00Z',
      updatedAt: '2026-12-09T09:00:00Z',
      submissionCount: 1,
      fieldCount: 2,
    });
    mocks.getFormSubmissions.mockResolvedValue([submission]);
  });

  it('shows resolved option labels in All Submissions preview and details without extra form fetches', async () => {
    const user = userEvent.setup();

    render(
      <MemoryRouter initialEntries={['/submissions']}>
        <Routes>
          <Route path="/submissions" element={<SubmissionsPage />} />
        </Routes>
      </MemoryRouter>
    );

    expect(await screen.findByText('Störung, 23')).toBeInTheDocument();
    expect(screen.queryByText(/option1/)).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'submissions.view' }));

    expect(await screen.findByText('Art')).toBeInTheDocument();
    expect(screen.getByText('Störung')).toBeInTheDocument();
    expect(screen.queryByText('option1')).not.toBeInTheDocument();
    expect(mocks.getForm).not.toHaveBeenCalled();
  });

  it('shows resolved option labels in form-specific submissions preview and details', async () => {
    const user = userEvent.setup();

    render(
      <MemoryRouter initialEntries={['/forms/42/submissions']}>
        <Routes>
          <Route path="/forms/:formId/submissions" element={<SubmissionsPage />} />
        </Routes>
      </MemoryRouter>
    );

    expect(await screen.findByText('Störung, 23')).toBeInTheDocument();
    expect(screen.queryByText(/option1/)).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'submissions.view' }));

    expect(await screen.findByText('Art')).toBeInTheDocument();
    expect(screen.getByText('Störung')).toBeInTheDocument();
    expect(screen.queryByText('option1')).not.toBeInTheDocument();
  });
});
