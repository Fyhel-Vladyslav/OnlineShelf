import React, { useEffect, useState } from 'react';
import { Form, Input, Button, Space, message, Select, Spin } from 'antd';
import { ITEM_COLOR_OPTIONS } from '@/pages/item/itemColors';
import { useShelfs } from '@/hooks/shelfs/useShelfs';
import { useAttributeValues } from '@/hooks/items/useAttributeValues';
import ImageShow from '@/components/ImageShow/ImageShow';
import { FavouriteButton } from '@/components/IsFavourite/IsFavourite';
import { useImage } from '@/hooks/items/useImage';
import { useRecogniozeExistingImage } from '@/hooks/image/useRecogniozeExistingImage';
import type { RecognizedImageAttributes } from '@/hooks/image/useRecogniozeExistingImage';
import { useRecognizeImageFile } from '@/hooks/image/useRecognizeImageFile';
import { CameraCaptureModal } from '@/components/CameraImagePick/CameraCaptureModal';

const { Option } = Select;

interface ItemFormProps {
  initialValues?: any;
  loading: boolean;
  onSubmit: (values: any, bigImageName: string | undefined) => void;
  onBack: () => void;
}

export const ItemForm: React.FC<ItemFormProps> = ({ initialValues, loading, onSubmit, onBack }) => {
  const [form] = Form.useForm();
  const isFavoriteFormValue = Form.useWatch('isFavorite', form);
  const [isDirty, setIsDirty] = useState(false);
  
  const { data: shelfs, isLoading: shelfsLoading } = useShelfs();
  const { data: attributeValues, isLoading: attributesLoading } = useAttributeValues();
  
  const [bigImageName, setBigImageName] = useState<string | undefined>(initialValues?.bigImage); 
  const { data: imageItem, isLoading: imageLoading } = useImage(bigImageName);
  
  const isFavorite = isFavoriteFormValue || false;

  const {
    refetch: refetchRecognizedAttributes,
    isFetching: isRecognizing,
  } = useRecogniozeExistingImage(bigImageName);
  const { mutateAsync: recognizeFile, isPending: isRecognizingFile } = useRecognizeImageFile();
  const [cameraOpen, setCameraOpen] = useState(false);

  const applyRecognized = (attrs: RecognizedImageAttributes | null | undefined) => {
    if (!attrs) { message.warning('Нічого не розпізнано'); return; }
    setIsDirty(true);
    form.setFieldsValue({ attributeMatterial: attrs.attributeMaterial, attributeType: attrs.attributeType });
    // Кольори замінюємо лише розпізнаними: порожня відповідь не має стирати вибране вручну
    if (attrs.attributeColorMain) form.setFieldValue('attributeColorMain', attrs.attributeColorMain);
    if (attrs.attributeColorSecond) form.setFieldValue('attributeColorSecond', attrs.attributeColorSecond);
  };

  const recognizeCurrent = async () => {
    try {
      // Щойно обраний або знятий файл ще не збережений: розпізнаємо його напряму
      const pickedFile = form.getFieldValue('bigImage');
      if (pickedFile instanceof File) { applyRecognized(await recognizeFile(pickedFile)); return; }
      if (!bigImageName) { message.info('Спочатку додайте фото'); return; }
      const res = await refetchRecognizedAttributes();
      applyRecognized(res.data);
    } catch { message.error('Не вдалося розпізнати зображення'); }
  };

  const handleCameraCapture = async (file: File) => {
    setCameraOpen(false);
    // Знімок стає фото речі; збережеться разом з формою, як і завантажений файл
    form.setFieldValue('bigImage', file);
    setIsDirty(true);
    try {
      applyRecognized(await recognizeFile(file));
    } catch { message.error('Не вдалося розпізнати зображення'); }
  };

  // Синхронізація початкових значень при завантаженні (актуально для редагування)
  useEffect(() => {
    if (initialValues) {
      form.setFieldsValue(initialValues);
      setBigImageName(initialValues.bigImage);
      setIsDirty(false);
    }
  }, [initialValues, form]);

  const getAttributeOptions = (typeName: string) => {
    const attribute = attributeValues?.find(attr => attr.typeName === typeName);
    return attribute?.options || [];
  };

  const handleToggleFavorite = () => {
    setIsDirty(true);
    form.setFieldValue('isFavorite', !isFavorite);
  };

  if (shelfsLoading || attributesLoading) {
    return <div style={{ color: 'white', textAlign: 'center' }}>Завантаження параметрів форми...</div>;
  }

  return (
    <Form
      form={form}
      layout="horizontal"
      labelAlign="left"
      onFinish={(values) => onSubmit(values, bigImageName)}
      onValuesChange={() => {
        const current = form.getFieldsValue(true);
        const hasName = current.name && current.name.trim().length > 0;
        const hasShelfId = current.shelfId !== undefined && current.shelfId !== null;
        setIsDirty(hasName && hasShelfId && JSON.stringify(current) !== JSON.stringify(initialValues));
      }}
      style={{ width: '100%', maxWidth: '1000px', background: 'transparent', boxShadow: 'none', padding: 0 }} 
    >
      {/* --- БЛОК ФОТОЗОНИ --- */}
      <div style={{ display: 'flex', flexDirection: 'column', alignItems: 'center', marginBottom: '40px', width: '100%', position: 'relative' }}>
        <FavouriteButton 
          isFavorite={!!isFavorite}
          onToggle={handleToggleFavorite}
          style={{ position: 'absolute', top: '20px', right: '20px', zIndex: 10, backgroundColor: 'transparent', border: 'none', padding: 0 }}
          //iconStyle={{ fontSize: '36px', color: '#ffb900' }}
        />

        <Form.Item name="bigImage" valuePropName="value" style={{ width: '100%', marginBottom: 0 ,borderRadius: '6px',padding: 10,border: '1px solid rgba(255, 255, 255, 0.4)',}}>
          <ImageShow 
            src={imageItem || ''} 
            alt="Поточна річ"
            onDeleteUrl={() => {
              setBigImageName(undefined);
              setIsDirty(true); // Форма стає dirty, бо ми видалили існуючу картинку
            }}
          />
        </Form.Item>

        {/* На ItemForm залишаються ТІЛЬКИ кнопки розпізнавання, без дублюючої кнопки Видалити */}
        <div style={{ display: 'flex', gap: '15px', width: '100%', maxWidth: '100%', marginTop: '20px' }}>
          <Button
            style={{ backgroundColor: '#f5f5f5', color: '#4a4a4a', height: '60px', width: '50%', fontSize: '16px', borderRadius: '8px', textWrap: 'wrap', lineHeight: '1.2' }}
            disabled={isRecognizing || isRecognizingFile}
            onClick={() => setCameraOpen(true)}
          >
            Розпізнати за допомогою камери
          </Button>
          <Button
            style={{ backgroundColor: '#f5f5f5', color: '#4a4a4a', height: '60px', width: '50%', fontSize: '16px', borderRadius: '8px', textWrap: 'wrap', lineHeight: '1.2' }}
            loading={isRecognizing || isRecognizingFile}
            onClick={recognizeCurrent}
          >
            Розпізнати поточне зображення
          </Button>
        </div>
      </div>

      <CameraCaptureModal open={cameraOpen} onCancel={() => setCameraOpen(false)} onCapture={handleCameraCapture} />

      {/* --- ПОЛЯ ФОРМИ --- */}
      <Form.Item name="name" label={<span style={{ fontSize: '18px', color: 'white' }}>Назва</span>} rules={[{ required: true, message: 'Введіть назву!' }]} style={{ marginBottom: '25px' }} labelCol={{ span: 4 }} wrapperCol={{ span: 20 }}>
        <Input style={{ backgroundColor: 'transparent', color: 'white', border: '1px solid rgba(255, 255, 255, 0.4)', height: '40px' }} />
      </Form.Item>

      <Form.Item name="shelfId" label={<span style={{ fontSize: '18px', color: 'white' }}>Полиця</span>} rules={[{ required: true, message: 'Оберіть полицю!' }]} style={{ marginBottom: '50px' }} labelCol={{ span: 4 }} wrapperCol={{ span: 20 }}>
        <Select placeholder="Оберіть полицю" style={{ width: '100%', height: '40px' }} className="dark-select" bordered={false}>
          {shelfs?.map(shelf => (<Option key={shelf.id} value={shelf.id}>{shelf.name}</Option>))}
        </Select>
      </Form.Item>

      {/* Рядок 1 — Кольори */}
      <div className="attribute-row" style={{ display: 'flex', flexWrap: 'wrap', gap: '20px', marginBottom: '25px' }}>
        <div className="attribute-field attribute-selector-field" style={{ flex: '1 1 250px' }}>
          <Form.Item name="attributeColorMain" label={<span style={{ fontSize: '16px', color: 'white' }}>Колір 1</span>} labelCol={{ span: 6 }} wrapperCol={{ span: 18 }} style={{ marginBottom: 0 }}>
            <Select placeholder="Оберіть колір" options={ITEM_COLOR_OPTIONS} style={{ width: '100%', height: '40px' }} className="dark-select-attribute" bordered={false} />
          </Form.Item>
        </div>
        <div className="attribute-field attribute-selector-field" style={{ flex: '1 1 250px' }}>
          <Form.Item name="attributeColorSecond" label={<span style={{ fontSize: '16px', color: 'white' }}>Колір 2</span>} labelCol={{ span: 6 }} wrapperCol={{ span: 18 }} style={{ marginBottom: 0 }}>
            <Select placeholder="Оберіть колір" options={ITEM_COLOR_OPTIONS} style={{ width: '100%', height: '40px' }} className="dark-select-attribute" bordered={false} />
          </Form.Item>
        </div>
      </div>

      {/* Рядок 2 — Type та Season */}
      <div className="attribute-row" style={{ display: 'flex', flexWrap: 'wrap', gap: '20px', marginBottom: '25px' }}>
        <div className="attribute-field attribute-selector-field" style={{ flex: '1 1 250px' }}>
          <Form.Item name="attributeType" label={<span style={{ fontSize: '16px', color: 'white' }}>Тип</span>} labelCol={{ span: 6 }} wrapperCol={{ span: 18 }} style={{ marginBottom: 0 }}>
            <Select placeholder="Оберіть тип" style={{ width: '100%', height: '40px' }} className="dark-select-attribute" bordered={false}>
              {getAttributeOptions('Type').map(option => <Option key={option.key} value={option.key}>{option.value}</Option>)}
            </Select>
          </Form.Item>
        </div>
        <div className="attribute-field attribute-selector-field" style={{ flex: '1 1 250px' }}>
          <Form.Item name="attributeSeason" label={<span style={{ fontSize: '16px', color: 'white' }}>Сезон</span>} labelCol={{ span: 6 }} wrapperCol={{ span: 18 }} style={{ marginBottom: 0 }}>
            <Select placeholder="Оберіть сезон" style={{ width: '100%', height: '40px' }} className="dark-select-attribute" bordered={false}>
              {getAttributeOptions('Season').map(option => <Option key={option.key} value={option.key}>{option.value}</Option>)}
            </Select>
          </Form.Item>
        </div>
      </div>

      {/* Рядок 3 — Pattern та Material */}
      <div className="attribute-row" style={{ display: 'flex', flexWrap: 'wrap', gap: '20px', marginBottom: '40px' }}>
        <div className="attribute-field attribute-selector-field" style={{ flex: '1 1 250px' }}>
          <Form.Item name="attributePattern" label={<span style={{ fontSize: '16px', color: 'white' }}>Візерунок</span>} labelCol={{ span: 6 }} wrapperCol={{ span: 18 }} style={{ marginBottom: 0 }}>
            <Select placeholder="Оберіть візерунок" style={{ width: '100%', height: '40px' }} className="dark-select-attribute" bordered={false}>
              {getAttributeOptions('Pattern').map(option => <Option key={option.key} value={option.key}>{option.value}</Option>)}
            </Select>
          </Form.Item>
        </div>
        <div className="attribute-field attribute-selector-field" style={{ flex: '1 1 250px' }}>
          <Form.Item name="attributeMatterial" label={<span style={{ fontSize: '16px', color: 'white' }}>Матеріал</span>} labelCol={{ span: 6 }} wrapperCol={{ span: 18 }} style={{ marginBottom: 0 }}>
            <Select placeholder="Оберіть матеріал" style={{ width: '100%', height: '40px' }} className="dark-select-attribute" bordered={false}>
              {getAttributeOptions('Material').map(option => <Option key={option.key} value={option.key}>{option.value}</Option>)}
            </Select>
          </Form.Item>
        </div>
      </div>

      <Form.Item name="isFavorite" initialValue={false} hidden><Input /></Form.Item>
      
      {/* КНОПКИ ЗБЕРЕЖЕННЯ */}
      <Form.Item wrapperCol={{ span: 24 }} style={{ textAlign: 'center', marginTop: '60px', marginBottom: 0 }}>
        <Space size="middle">
          <Button type="primary" htmlType="submit" loading={loading} disabled={!isDirty} style={{ backgroundColor: isDirty ? "#377cf6" : "#f1f1f1", color: isDirty ? "white" : "rgba(0, 0, 0, 0.4)", borderRadius: '6px', fontSize: '18px', padding: '8px 25px' }}>
            Зберегти
          </Button>
          <Button onClick={onBack} style={{ backgroundColor: "white", color: "#3c3c3c", borderRadius: '6px', fontSize: '18px', padding: '8px 25px' }}>
            Назад
          </Button>
        </Space>
      </Form.Item>

      <style>{`
        .ant-select-selector { border-radius: 6px !important; font-size: 16px !important; }
        .dark-select .ant-select-selector, .dark-select-attribute .ant-select-selector { background-color: transparent !important; border: 1px solid rgba(255, 255, 255, 0.4) !important; color: white !important; box-shadow: none !important; }
        .dark-select-attribute .ant-select-selector { height: 40px !important; }
        .dark-select .ant-select-selection-item, .dark-select-attribute .ant-select-selection-item { color: white !important; line-height: 38px !important; }
        .ant-select-arrow { color: rgba(255, 255, 255, 0.6) !important; font-size: 14px !important; }
      `}</style>
    </Form>
  );
};