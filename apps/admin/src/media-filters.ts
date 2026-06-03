export interface MediaFilters {
  keyword: string;
  contentType: string;
  referenceState: string;
  uploadedFrom: string;
  uploadedTo: string;
}

export function buildMediaQuery(filters: MediaFilters): string {
  const query = new URLSearchParams();

  if (filters.keyword.trim()) {
    query.set("keyword", filters.keyword.trim());
  }

  if (filters.contentType) {
    query.set("contentType", filters.contentType);
  }

  if (filters.referenceState) {
    query.set("referenceState", filters.referenceState);
  }

  if (filters.uploadedFrom) {
    query.set("uploadedFrom", filters.uploadedFrom);
  }

  if (filters.uploadedTo) {
    query.set("uploadedTo", filters.uploadedTo);
  }

  return query.size ? `?${query}` : "";
}
