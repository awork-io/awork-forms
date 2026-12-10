import {
  isFileValue,
  isFileValueArray,
  resolveFieldOptionLabel,
  type FieldOptionLabels,
} from '@/lib/form-types';

export function parseSubmissionData(dataJson: string): Record<string, unknown> {
  try {
    return JSON.parse(dataJson);
  } catch {
    return {};
  }
}

export function getSubmissionPreview(
  dataJson: string,
  fieldOptionLabels?: FieldOptionLabels
): string {
  const data = parseSubmissionData(dataJson);
  const entries = Object.entries(data);
  if (entries.length === 0) return '-';

  const preview = entries.slice(0, 2).map(([fieldId, value]) => {
    if (isFileValue(value)) return value.fileName;
    if (isFileValueArray(value)) return value.map((file) => file.fileName).join(', ');
    const strValue = Array.isArray(value)
      ? value
          .map((item) =>
            typeof item === 'string'
              ? resolveFieldOptionLabel(fieldId, item, fieldOptionLabels)
              : String(item)
          )
          .join(', ')
      : typeof value === 'string'
        ? resolveFieldOptionLabel(fieldId, value, fieldOptionLabels)
        : String(value);
    return strValue.length > 25 ? `${strValue.substring(0, 25)}...` : strValue;
  });

  return preview.join(', ');
}
