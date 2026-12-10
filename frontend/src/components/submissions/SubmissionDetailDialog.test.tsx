import { render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import type { Submission } from '@/lib/api';
import { SubmissionDetailDialog } from './SubmissionDetailDialog';

vi.mock('react-i18next', () => ({
  useTranslation: () => ({ t: (key: string) => key }),
}));

const submission: Submission = {
  id: 1,
  formId: 1,
  formName: 'Briefing',
  dataJson: JSON.stringify({ attachments: [] }),
  status: 'completed',
  createdAt: '2026-09-18T12:00:00Z',
  updatedAt: '2026-09-18T12:00:00Z',
};

describe('SubmissionDetailDialog', () => {
  it('shows the empty value placeholder for an empty file array', () => {
    render(
      <SubmissionDetailDialog
        open
        onOpenChange={vi.fn()}
        submission={submission}
        fieldLabels={{ attachments: 'Attachments' }}
        formatFullDate={() => '18 September 2026'}
      />
    );

    expect(screen.getByText('submissions.emptyValue')).toBeInTheDocument();
  });

  it('shows option labels for select and multiselect answers and keeps raw values for removed options', () => {
    const optionSubmission: Submission = {
      ...submission,
      dataJson: JSON.stringify({
        art: 'option1',
        topics: ['option1', 'option2', 'removed-option'],
      }),
    };

    render(
      <SubmissionDetailDialog
        open
        onOpenChange={vi.fn()}
        submission={optionSubmission}
        fieldLabels={{ art: 'Art', topics: 'Themen' }}
        fieldOptionLabels={{
          art: { option1: 'Störung', option2: 'Anfrage' },
          topics: { option1: 'Support', option2: 'Billing' },
        }}
        formatFullDate={() => '18 September 2026'}
      />
    );

    expect(screen.getByText('Störung')).toBeInTheDocument();
    expect(screen.getByText('Support')).toBeInTheDocument();
    expect(screen.getByText('Billing')).toBeInTheDocument();
    expect(screen.getByText('removed-option')).toBeInTheDocument();
    expect(screen.queryByText('option1')).not.toBeInTheDocument();
  });
});
