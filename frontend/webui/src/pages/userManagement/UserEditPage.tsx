import React, { useState, useEffect } from 'react';
import { Form, Input, Button, Select, Space, message } from 'antd';
import { useParams, useNavigate } from 'react-router-dom';
import './UserEditPage.css';
import './UserManagementPage.css';
import { useUser } from '@/hooks/users/useUser';
import { useRolesList } from '@/hooks/roles/useRolesList';
import type { UserDto } from '@/api/users/userApi';
import { userStateOptions } from '@/api/users/userState';

import isEqual from 'lodash/isEqual';
import { useUpdateUser } from '@/hooks/users/useUpdateUser ';

const { Option } = Select;


const UserEditPage: React.FC = () => {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const [form] = Form.useForm();
  const [loading, setLoading] = useState(false);
  const { data: roles, isLoading: rolesLoading } = useRolesList();
  const { data: user, isLoading, error } = useUser(id);
  const [initialValues, setInitialValues] = useState<any>(null);
  const [isDirty, setIsDirty] = useState(false);
  const updateUser = useUpdateUser();
  
  useEffect(() => {
    if (user && roles) {
      const userRoleIds = user.roles.map(roleName => {
        const role = roles.find(r => r.name === roleName);
        return role ? role.id : null;
      }).filter(id => id !== null);
      form.setFieldsValue({
        ...user,
        role: userRoleIds,
      });
      setInitialValues(user);
    }
  }, [user, roles, form]);

  useEffect(() => {
    if (error) {
      message.error("Користувача не знайдено");
      navigate("/user-management");
    }
  }, [error, navigate]);

  if (isLoading || rolesLoading) {
    return <div>Завантаження...</div>;
  }

  const handleSubmit = async (values: any) => {
    setLoading(true);
    try {
      console.log('Updating user:', values);

      const payload: UserDto = {
        ...user,        // existing values (id, dates, etc.)
        ...values,     // overridden editable fields

      };
      
      updateUser.mutate(payload, {
        onSuccess: () => {
          // after successful update
          const updatedValues = form.getFieldsValue(true);
    
          setInitialValues(updatedValues);
          setIsDirty(false);
        }
      })
    }
     catch (error) {
      message.error('Не вдалося оновити користувача');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="user-edit-page">
      <h1>Редагування користувача</h1>
      <Form
        form={form}
        layout="horizontal"
        onFinish={handleSubmit}
        style={{ maxWidth: 800 }}
        labelCol={{ span: 6 }}
        wrapperCol={{ span: 18 }}
        onValuesChange={() => {
          if (!initialValues) return;
      
          const current = form.getFieldsValue(true);
      
          const normalize = (v: any) => ({
            ...v,
            roleIds: [...(v.roleIds ?? [])].sort(),
          });
      
          setIsDirty(
            !isEqual(
              normalize(current),
              normalize(initialValues)
            )
          );
        }}
      >
        <Form.Item
          name="email"
          label="Електронна пошта"
          rules={[
            { required: true, message: 'Введіть електронну пошту!' },
            { type: 'email', message: 'Введіть дійсну адресу електронної пошти!' }
          ]}
        >
          <Input />
        </Form.Item>

        <Form.Item
          name="login"
          label="Логін"
          rules={[{ required: true, message: 'Введіть логін!' }]}
        >
          <Input />
        </Form.Item>

        <Form.Item
          name="state"
          label="Стан"
          rules={[{ required: true, message: 'Введіть стан!' }]}
        >
          {/* Значення в БД число, а на екрані текст зі словника userState.ts */}
          <Select options={userStateOptions} placeholder="Оберіть стан" />
        </Form.Item>

        <Form.Item
          name="roles"
          label="Ролі"
        >
          <Select mode="multiple" placeholder="Оберіть ролі">
          {roles?.map(role => (
              <Option key={role.id} value={role.name}>
                  {role.name}
              </Option>
            ))}
          </Select>
        </Form.Item>

        <Form.Item wrapperCol={{ span: 24 }}>
  <div style={{ textAlign: 'center' }}>
    <Space>
      <Button type="primary" htmlType="submit" loading={loading} disabled={!isDirty}>
        Зберегти
      </Button>
      <Button onClick={() => navigate('/user-management')}>
        Назад
      </Button>
    </Space>
  </div>
</Form.Item>
      </Form>
    </div>
  );
};

export default UserEditPage;
