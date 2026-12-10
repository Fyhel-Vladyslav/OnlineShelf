import { httpClient } from "../httpClient";
//import { httpClient } from "../!localHttpClient";

export type UserDto = {
  id: string;
  login: string;
  email: string;
  dateCreated: string;
  updatedAt: string;
  roles: string[];
  emailVerified: boolean;
  state: number;
  avatar: string | null;
};

export type GetUsersResponse = {
  users: UserDto[];
};

export type TokenResponse = {
  accessToken: string;
  refreshAccessToken: string;
};

export const userApi = {
  getUsers: () =>
    httpClient.get<GetUsersResponse>("/users/all"),

  getUserById: (userId: string) =>
    httpClient.post<UserDto>("/users", {
      userId,
    }),

  UpdateUser: (newUser: UserDto) =>
    httpClient.post<UserDto>("/users/update-user", {
      newUser,
    }),
    
  deleteUser: (userId: string) =>
    httpClient.delete<UserDto>(`/users/${userId}`),

  /** Самореєстрація: користувач одержує стан New і лист підтвердження. 409, якщо логін або пошта зайняті. */
  register: (login: string, email: string, password: string) =>
    httpClient.post<UserDto>("/users/add-user", {
      newUser: { login, email, password },
    }),

  /** Підтвердження пошти за токеном із листа (анонімно). */
  confirmEmail: (token: string) =>
    httpClient.post<void>("/users/confirm-email", { token }),

  /** Повторний лист підтвердження; не частіше ніж раз на хвилину (інакше 429). */
  resendConfirmation: () =>
    httpClient.post<void>("/users/resend-confirmation"),

  signIn: async (login: string, password: string) => {
    const response = await httpClient.post<TokenResponse>("/users/sign-in", {
      login, 
      password
    });
        
console.log(response.data);

    return response.data;
  },
};