import type { TFunction } from 'i18next';

// Field types supported by the form editor
export type FieldType =
  | 'text'
  | 'email'
  | 'number'
  | 'textarea'
  | 'select'
  | 'multiselect'
  | 'rating'
  | 'checkbox'
  | 'date'
  | 'file'
  | 'section'
  | 'divider';

export interface SelectOption {
  label: string;
  value: string;
}

export interface FieldTranslation {
  label?: string;
  placeholder?: string;
  options?: Record<string, string>;
  ratingMinLabel?: string;
  ratingMaxLabel?: string;
}

export type RatingStyle = 'stars' | 'numbers';

export const RATING_MIN_SCALE = 3;
export const RATING_MAX_SCALE = 10;
export const RATING_DEFAULT_SCALE = 5;

// Clamp the configured rating scale to a supported range (fallback: 5 steps)
export function getRatingMax(field: Pick<FormField, 'ratingMax'>): number {
  const value = Number(field.ratingMax);
  if (!Number.isInteger(value)) return RATING_DEFAULT_SCALE;
  return Math.min(RATING_MAX_SCALE, Math.max(RATING_MIN_SCALE, value));
}

// Numeric scales may start at 0 (e.g. NPS 0-10); star scales always start at 1.
// The backend mirrors this rule when validating submissions.
export function getRatingMin(field: Pick<FormField, 'ratingMin' | 'ratingStyle'>): 0 | 1 {
  return field.ratingStyle === 'numbers' && field.ratingMin === 0 ? 0 : 1;
}

export function getRatingSteps(field: Pick<FormField, 'ratingMax' | 'ratingMin' | 'ratingStyle'>): number[] {
  const min = getRatingMin(field);
  const max = getRatingMax(field);
  return Array.from({ length: max - min + 1 }, (_, index) => min + index);
}

export interface FormField {
  id: string;
  type: FieldType;
  label: string;
  placeholder?: string;
  required: boolean;
  translations?: Record<string, FieldTranslation>;
  options?: SelectOption[]; // For select fields
  acceptedFileTypes?: string; // For file fields (e.g., ".pdf,.doc,.docx")
  maxFileSizeMB?: number; // For file fields
  ratingMax?: number; // For rating fields (highest value, 3-10)
  ratingMin?: 0 | 1; // For rating fields (lowest value; 0 only for numeric style)
  ratingStyle?: RatingStyle; // For rating fields (stars or numeric scale)
  ratingMinLabel?: string; // For rating fields (label for lowest value)
  ratingMaxLabel?: string; // For rating fields (label for highest value)
}

export interface FormFieldWithPosition extends FormField {
  order: number;
}

// Field type metadata for the sidebar
export interface FieldTypeInfo {
  type: FieldType;
  label: string;
  icon: string;
  description: string;
}

export const FIELD_TYPES: FieldTypeInfo[] = [
  {
    type: 'text',
    label: 'Text',
    icon: 'Type',
    description: 'Single line text input',
  },
  {
    type: 'email',
    label: 'Email',
    icon: 'Mail',
    description: 'Email address input',
  },
  {
    type: 'number',
    label: 'Number',
    icon: 'Hash',
    description: 'Numeric input',
  },
  {
    type: 'textarea',
    label: 'Long Text',
    icon: 'AlignLeft',
    description: 'Multi-line text area',
  },
  {
    type: 'select',
    label: 'Dropdown',
    icon: 'ChevronDown',
    description: 'Select from options',
  },
  {
    type: 'multiselect',
    label: 'Multi Select',
    icon: 'ListChecks',
    description: 'Select multiple options',
  },
  {
    type: 'rating',
    label: 'Rating',
    icon: 'Star',
    description: 'Star or numeric rating scale',
  },
  {
    type: 'checkbox',
    label: 'Checkbox',
    icon: 'CheckSquare',
    description: 'Yes/No checkbox',
  },
  {
    type: 'date',
    label: 'Date',
    icon: 'Calendar',
    description: 'Date picker',
  },
  {
    type: 'file',
    label: 'File Upload',
    icon: 'Paperclip',
    description: 'Upload files',
  },
  {
    type: 'section',
    label: 'Section',
    icon: 'Heading1',
    description: 'Header with optional text',
  },
  {
    type: 'divider',
    label: 'Divider',
    icon: 'Minus',
    description: 'Visual separator',
  },
];

const FIELD_TYPE_TRANSLATION_KEYS: Record<
  FieldType,
  { labelKey: string; descriptionKey: string; defaultLabelKey: string }
> = {
  text: {
    labelKey: 'fieldTypes.text.label',
    descriptionKey: 'fieldTypes.text.description',
    defaultLabelKey: 'fieldDefaults.text',
  },
  email: {
    labelKey: 'fieldTypes.email.label',
    descriptionKey: 'fieldTypes.email.description',
    defaultLabelKey: 'fieldDefaults.email',
  },
  number: {
    labelKey: 'fieldTypes.number.label',
    descriptionKey: 'fieldTypes.number.description',
    defaultLabelKey: 'fieldDefaults.number',
  },
  textarea: {
    labelKey: 'fieldTypes.textarea.label',
    descriptionKey: 'fieldTypes.textarea.description',
    defaultLabelKey: 'fieldDefaults.textarea',
  },
  select: {
    labelKey: 'fieldTypes.select.label',
    descriptionKey: 'fieldTypes.select.description',
    defaultLabelKey: 'fieldDefaults.select',
  },
  multiselect: {
    labelKey: 'fieldTypes.multiselect.label',
    descriptionKey: 'fieldTypes.multiselect.description',
    defaultLabelKey: 'fieldDefaults.multiselect',
  },
  rating: {
    labelKey: 'fieldTypes.rating.label',
    descriptionKey: 'fieldTypes.rating.description',
    defaultLabelKey: 'fieldDefaults.rating',
  },
  checkbox: {
    labelKey: 'fieldTypes.checkbox.label',
    descriptionKey: 'fieldTypes.checkbox.description',
    defaultLabelKey: 'fieldDefaults.checkbox',
  },
  date: {
    labelKey: 'fieldTypes.date.label',
    descriptionKey: 'fieldTypes.date.description',
    defaultLabelKey: 'fieldDefaults.date',
  },
  file: {
    labelKey: 'fieldTypes.file.label',
    descriptionKey: 'fieldTypes.file.description',
    defaultLabelKey: 'fieldDefaults.file',
  },
  section: {
    labelKey: 'fieldTypes.section.label',
    descriptionKey: 'fieldTypes.section.description',
    defaultLabelKey: 'fieldDefaults.section',
  },
  divider: {
    labelKey: 'fieldTypes.divider.label',
    descriptionKey: 'fieldTypes.divider.description',
    defaultLabelKey: 'fieldDefaults.divider',
  },
};

const FIELD_TYPE_FALLBACKS: Record<
  FieldType,
  { label: string; description: string; defaultLabel: string }
> = {
  text: {
    label: 'Text',
    description: 'Single line text input',
    defaultLabel: 'Text Field',
  },
  email: {
    label: 'Email',
    description: 'Email address input',
    defaultLabel: 'Email Address',
  },
  number: {
    label: 'Number',
    description: 'Numeric input',
    defaultLabel: 'Number',
  },
  textarea: {
    label: 'Long Text',
    description: 'Multi-line text area',
    defaultLabel: 'Description',
  },
  select: {
    label: 'Dropdown',
    description: 'Select from options',
    defaultLabel: 'Select Option',
  },
  multiselect: {
    label: 'Multi Select',
    description: 'Select multiple options',
    defaultLabel: 'Select Options',
  },
  rating: {
    label: 'Rating',
    description: 'Star or numeric rating scale',
    defaultLabel: 'How satisfied are you?',
  },
  checkbox: {
    label: 'Checkbox',
    description: 'Yes/No checkbox',
    defaultLabel: 'I agree',
  },
  date: {
    label: 'Date',
    description: 'Date picker',
    defaultLabel: 'Date',
  },
  file: {
    label: 'File Upload',
    description: 'Upload files',
    defaultLabel: 'Attachment',
  },
  section: {
    label: 'Section',
    description: 'Header with optional text',
    defaultLabel: 'Section title',
  },
  divider: {
    label: 'Divider',
    description: 'Visual separator',
    defaultLabel: 'Divider',
  },
};

const OPTION_LABEL_KEYS = {
  option1: 'fieldDefaults.option1',
  option2: 'fieldDefaults.option2',
} as const;

export function getFieldTypeLabel(type: FieldType, t?: TFunction): string {
  const meta = FIELD_TYPE_TRANSLATION_KEYS[type];
  if (!meta) return type;
  if (t) return t(meta.labelKey);
  return FIELD_TYPE_FALLBACKS[type].label;
}

export function getFieldTypeDescription(type: FieldType, t?: TFunction): string {
  const meta = FIELD_TYPE_TRANSLATION_KEYS[type];
  if (!meta) return type;
  if (t) return t(meta.descriptionKey);
  return FIELD_TYPE_FALLBACKS[type].description;
}

export function getTranslatedFieldTypes(t?: TFunction): FieldTypeInfo[] {
  return FIELD_TYPES.map((fieldType) => ({
    ...fieldType,
    label: getFieldTypeLabel(fieldType.type, t),
    description: getFieldTypeDescription(fieldType.type, t),
  }));
}

export function isInputField(field: FormField): boolean {
  return field.type !== 'section' && field.type !== 'divider';
}

// Create a new field with default values
export function createField(type: FieldType, t?: TFunction): FormField {
  const baseField = {
    id: crypto.randomUUID(),
    type,
    label: getDefaultLabel(type, t),
    required: false,
    placeholder: '',
  };

  if (type === 'select' || type === 'multiselect') {
    return {
      ...baseField,
      options: [
        { label: getDefaultOptionLabel('option1', t), value: 'option1' },
        { label: getDefaultOptionLabel('option2', t), value: 'option2' },
      ],
    };
  }

  if (type === 'rating') {
    return {
      ...baseField,
      ratingMax: RATING_DEFAULT_SCALE,
      ratingStyle: 'stars',
    };
  }

  if (type === 'file') {
    return {
      ...baseField,
      maxFileSizeMB: 10,
    };
  }

  return baseField;
}

function getDefaultLabel(type: FieldType, t?: TFunction): string {
  const meta = FIELD_TYPE_TRANSLATION_KEYS[type];
  if (meta && t) {
    return t(meta.defaultLabelKey);
  }
  switch (type) {
    case 'text':
      return 'Text Field';
    case 'email':
      return 'Email Address';
    case 'number':
      return 'Number';
    case 'textarea':
      return 'Description';
    case 'select':
      return 'Select Option';
    case 'multiselect':
      return 'Select Options';
    case 'rating':
      return 'How satisfied are you?';
    case 'checkbox':
      return 'I agree';
    case 'date':
      return 'Date';
    case 'file':
      return 'Attachment';
    case 'section':
      return 'Section title';
    case 'divider':
      return 'Divider';
    default:
      return 'Field';
  }
}

function getDefaultOptionLabel(
  option: keyof typeof OPTION_LABEL_KEYS,
  t?: TFunction
): string {
  if (t) {
    return t(OPTION_LABEL_KEYS[option]);
  }
  return option === 'option1' ? 'Option 1' : 'Option 2';
}

// File value type from form submissions
export interface FileValue {
  fileName: string;
  fileUrl: string;
  fileSize?: number;
}

export const MAX_FILES_PER_FIELD = 20;

// Check if a value is a file object (uploaded file metadata)
export function isFileValue(value: unknown): value is FileValue {
  return (
    typeof value === 'object' &&
    value !== null &&
    'fileName' in value &&
    'fileUrl' in value &&
    typeof (value as Record<string, unknown>).fileName === 'string' &&
    typeof (value as Record<string, unknown>).fileUrl === 'string'
  );
}

export function isFileValueArray(value: unknown): value is FileValue[] {
  return Array.isArray(value) && value.every(isFileValue);
}

// Format file size for display
export function formatFileSize(bytes?: number): string {
  if (!bytes) return '';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

export type FieldOptionLabels = Record<string, Record<string, string>>;

export function parseFormFields(fieldsJson: string | undefined): FormField[] {
  if (!fieldsJson) return [];
  try {
    const parsed = JSON.parse(fieldsJson);
    return Array.isArray(parsed) ? (parsed as FormField[]) : [];
  } catch {
    return [];
  }
}

// Parse form fields to get field ID to label mapping
export function getFieldLabels(fieldsJson: string | undefined): Record<string, string> {
  return parseFormFields(fieldsJson).reduce((acc, field) => {
    acc[field.id] = field.label;
    return acc;
  }, {} as Record<string, string>);
}

// Parse select and multiselect fields to map field ID -> option value -> readable label
export function getFieldOptionLabels(fieldsJson: string | undefined): FieldOptionLabels {
  return parseFormFields(fieldsJson).reduce((acc, field) => {
    if ((field.type !== 'select' && field.type !== 'multiselect') || !field.options?.length) {
      return acc;
    }

    const optionLabels: Record<string, string> = {};
    for (const option of field.options) {
      if (typeof option.label === 'string' && option.label.trim()) {
        optionLabels[option.value] = option.label;
      }
    }

    if (Object.keys(optionLabels).length > 0) {
      acc[field.id] = optionLabels;
    }

    return acc;
  }, {} as FieldOptionLabels);
}

export function resolveFieldOptionLabel(
  fieldId: string,
  value: string,
  fieldOptionLabels?: FieldOptionLabels
): string {
  if (!fieldOptionLabels || !Object.prototype.hasOwnProperty.call(fieldOptionLabels, fieldId)) {
    return value;
  }

  const optionLabels = fieldOptionLabels[fieldId];
  return Object.prototype.hasOwnProperty.call(optionLabels, value) ? optionLabels[value] : value;
}
