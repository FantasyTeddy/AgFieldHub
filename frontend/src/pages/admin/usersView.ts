/** What the list shows: the search and the page. */
export interface UsersView {
  search: string;
  page: number;
}

export const firstUsers: UsersView = { search: "", page: 1 };
