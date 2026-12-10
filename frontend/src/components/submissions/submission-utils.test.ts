import { describe, expect, it } from 'vitest';
import { getSubmissionPreview } from './submission-utils';

describe('getSubmissionPreview', () => {
  it('lists all uploaded file names', () => {
    const dataJson = JSON.stringify({
      attachment: [
        { fileName: 'brief.pdf', fileUrl: '/api/files/one' },
        { fileName: 'image.png', fileUrl: '/api/files/two' },
      ],
    });

    expect(getSubmissionPreview(dataJson)).toBe('brief.pdf, image.png');
  });

  it('resolves renamed select and multiselect option labels in previews', () => {
    const dataJson = JSON.stringify({
      art: 'option1',
      topics: ['option1', 'option2'],
    });
    const optionLabels = {
      art: { option1: 'Störung', option2: 'Anfrage' },
      topics: { option1: 'Support', option2: 'Billing' },
    };

    expect(getSubmissionPreview(dataJson, optionLabels)).toBe('Störung, Support, Billing');
  });

  it('falls back to raw values for removed options and leaves non-option fields unchanged', () => {
    const dataJson = JSON.stringify({
      art: 'option3',
      notes: 'option1',
    });
    const optionLabels = {
      art: { option1: 'Störung' },
    };

    expect(getSubmissionPreview(dataJson, optionLabels)).toBe('option3, option1');
  });
});
