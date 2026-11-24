import React, { useEffect, useState } from 'react';
import styles from './ShelfsPage.module.css';
import type { CreateShelfDto, ShelfsDto, UpdateShelfDto } from '@/api/shelfs/shelfsApi';
import Shelf from './components/Shelf/ShelfComponent';
import { DndContext, DragOverlay, MouseSensor, TouchSensor, useDroppable, useSensor, useSensors, type DragEndEvent, type DragStartEvent } from '@dnd-kit/core';
import Item from './components/Item/ItemComponent';
import { Button, Drawer, Empty, Spin } from 'antd';
import { CheckSquareFilled, PictureOutlined, PlusOutlined } from '@ant-design/icons';


import { useShelfs } from '@/hooks/shelfs/useShelfs';
import { useNotification } from '@/notification/useNotification';
import { EditModal } from './components/EditModal/EditModal';

import { useUpdateShelf } from '@/hooks/shelfs/useUpdateShelf';
import { useCreateShelf } from '@/hooks/shelfs/useCreateShelf';
import { useDeleteItem } from '@/hooks/shelfs/useDeleteItem';
import { useDeleteShelf } from '@/hooks/shelfs/useDeleteShelf';
import { notificationColours } from '@/notification/notificationColours';
import { isAxiosError } from 'axios';
import { useNavigate } from 'react-router-dom';
import { useMoveItem } from '@/hooks/items/useMoveItem';
import type { MoveItemParams } from '@/api/shelfs/itemsApi';
import { Modal } from 'antd'; // Imported Modal
import ImageShow from '@/components/ImageShow/ImageShow';


const USE_MOCK_DATA = false;

const mockData: ShelfsDto[] = [
  {
    id: "shelf-1",
    name: "Main Shelf",
    items: [],
  },
];


const ShelfsPage: React.FC = () => {
  // 1. Fetch real data via hook
  const { data: realShelfs, isLoading: realIsLoading, error: realError } = useShelfs();

  // 2. Fallback to mock data if the toggle is true
  const shelfs = USE_MOCK_DATA ? mockData : realShelfs;
  const isLoading = USE_MOCK_DATA ? false : realIsLoading;
  const error = USE_MOCK_DATA ? null : realError;

  const shelfsData = shelfs ?? [];
  const [activeId, setActiveId] = useState<string | null>(null);
  const activeItem = shelfsData.flatMap(s => s.items).find(i => i.id === activeId);
  const [activeType, setActiveType] = useState<'shelf' | 'item' | null>(null);
  const [isDragging, setIsDragging] = useState(false);
  const { notify } = useNotification();
  const [isModalVisible, setIsModalVisible] = useState(false);
  const [newShelfName, setNewName] = useState('');
  const [selectedShelf, setSelectedShelf] = useState<ShelfsDto | null>(null);
  
  // State to manage the declarative delete confirmation modal
  const [shelfToDelete, setShelfToDelete] = useState<string | null>(null);

  // Панель із зображенням (висувна, закрита за замовчуванням)
  const [isSidebarOpen, setIsSidebarOpen] = useState(false);

  // Selected image in sidebar (for future save action)
  const [selectedImage, setSelectedImage] = useState<File | undefined>();

  // Placeholder for future save-image action
  const handleSaveImage = () => {
    // TODO: implement image save logic
    console.log('Save image', selectedImage);
  };

  const isSaveDisabled = !selectedImage;

  const updateShelf = useUpdateShelf();
  const createShelf = useCreateShelf();
  const moveItem = useMoveItem();
  const deleteItem = useDeleteItem();
  const deleteShelf = useDeleteShelf();
  const navigate = useNavigate();

  // Помилку завантаження показуємо через сповіщення (не з тіла рендеру)
  useEffect(() => {
    if (error) notify({ text: error.message, time: 3000 });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [error]);

  const sensors = useSensors(
    useSensor(MouseSensor, {
      activationConstraint: {
        distance: 5, 
      },
    }),
    useSensor(TouchSensor, {
      activationConstraint: {
        delay: 250, 
        tolerance: 5,
      },
    })
  );

  const handleMoveItem = (itemId: string, shelfId: string) => {
    const payload: MoveItemParams = {
      itemId: itemId,
      newShelfId: shelfId
    };
    
    moveItem.mutate(payload, {
      onError: (error) => { 
        console.log('Failed to move Item');
        let code: number | undefined;

        if (isAxiosError(error)) {
          code = error.response?.status;
        }
      
        notify({
          code: code,
          text: error.message,
          time: 3000,
        })
      }
    });
  }

  const handleCreateShelfClick = () => {
    let defaultName = "new shelf";
    if(shelfs != null && shelfs.length > 0) {
      for(let i = 1; i < shelfs.length + 1; i++) {
        if(shelfs.find(sh => sh.name == `${defaultName} ${i}`) == null) {
          defaultName += ` ${i}`;
          break;
        }
      }
    }
    setNewName(defaultName);
    setIsModalVisible(true);
  }

  const handleCreateItemClick = () => {
    navigate("/create-item");
  }
  
  const handleSave = () => {
    if(selectedShelf == null) {
      try {
        const payload: CreateShelfDto = {
          name: newShelfName,
        };
        createShelf.mutate(payload, {
          onSuccess: () => {
            setIsModalVisible(false);
            setNewName('');
            setSelectedShelf(null);
                        
            notify({
              text: `Shelf ${newShelfName} created successfully`,
              colour: notificationColours.Green,
              time: 3000,
            })
          },
          onError: (error) => { 
            let code: number | undefined;
            if (isAxiosError(error)) {
              code = error.response?.status;
            }
            notify({
              code: code,
              text: error.message,
              time: 3000,
            })
          }
        });
      } catch (error) {
        notify({
          colour: notificationColours.Red,
          code: 500,
          text: "Unexpected error",
          time: 3000,
        })
      }
    } else {
      if(selectedShelf?.id && newShelfName) {
        try {
          const payload: UpdateShelfDto = {
            id: selectedShelf.id,
            name: newShelfName,
          };
  
          updateShelf.mutate(payload, {
            onSuccess: () => {
              notify({
                text: `Shelf ${newShelfName} updated successfully`,
                colour: notificationColours.Green,
                time: 3000,
              })
              setIsModalVisible(false);
              setNewName('');
              setSelectedShelf(null);
            },
            onError: () => {
              console.log('Failed to update Shelf', selectedShelf);
            }
          });
        } catch (error) {
          console.log('Failed to update Shelf', selectedShelf);
        }
      }
    }
  };

  const handleCancel = () => {
    setNewName(selectedShelf?.name || "");
  };

  const handleClose = () => {
    setIsModalVisible(false);
    setNewName('');
    setSelectedShelf(null);
  };

  // Extracted core delete logic
  const executeDeleteShelf = (id: string) => {
    deleteShelf.mutate(id, {
      onSuccess: () => {
        console.log('Shelf deleted successfully');
        setShelfToDelete(null); // Close modal on success
      },
      onError: (error) => { 
        console.log('Failed to delete Shelf');
        let code: number | undefined;
        if (isAxiosError(error)) {
          code = error.response?.status;
        }
        notify({
          code: code,
          text: error.message,
          time: 3000,
        });
        setShelfToDelete(null); // Close modal even on error
      }
    });
  };

  const handleDragStart = (event: DragStartEvent) => {
    const { active } = event;
    setActiveId(active.id as string);
    setActiveType(active.data.current?.type);
    setIsDragging(true);
  };

  const handleDragEnd = (event: DragEndEvent) => {
    const { active, over } = event;
    setIsDragging(false);

    if (over) {
      const overId = over.id as string;
      const activeId = active.id as string;

      if (overId === 'delete-zone') {
        if (activeType === 'item') {
          deleteItem.mutate(activeId, {
            onSuccess: () => console.log('Item deleted successfully'),
            onError: (error) => { 
              let code: number | undefined;
              if (isAxiosError(error)) code = error.response?.status;
              notify({ code, text: error.message, time: 3000 });
            }
          });
        }

        if (activeType === 'shelf') {
          const targetShelf = shelfsData.find(s => s.id === activeId);
          // If shelf has items, open the confirmation modal via state
          if (targetShelf?.items.length && targetShelf.items.length > 0) {
            setShelfToDelete(activeId); 
          } else {
            // Delete immediately if empty
            executeDeleteShelf(activeId); 
          }
        }
      } else if (activeType === 'item' && overId.startsWith('shelf-')) {
        const targetShelfId = overId.replace('shelf-', '');
        handleMoveItem(activeId, targetShelfId);
      }
    }
    setActiveId(null);
    setActiveType(null);
  };

  if (isLoading) {
    return (
      <div className={styles.stateBox}>
        <Spin size="large" />
      </div>
    );
  }
  if (error) {
    return (
      <div className={styles.stateBox}>
        <Empty description={<span className={styles.stateText}>Error loading shelfs</span>} />
      </div>
    );
  }

  const totalItems = shelfsData.reduce((sum, sh) => sum + sh.items.length, 0);

  return (
    <DndContext sensors={sensors} onDragStart={handleDragStart} onDragEnd={handleDragEnd}>
      <DragOverlay>
        {activeType === 'item' && activeItem && (
          <Item item={activeItem} isOverlay />
        )}
      </DragOverlay>

      <div className={styles.pageWrapper}>
        <header className={styles.controls}>
          <div className={styles.titleBlock}>
            <h1 className={styles.pageTitle}>My wardrobe</h1>
            <span className={styles.summary}>
              {shelfsData.length} {shelfsData.length === 1 ? 'shelf' : 'shelves'} · {totalItems} {totalItems === 1 ? 'item' : 'items'}
            </span>
          </div>
          <div className={styles.actions}>
            <Button
              size="large"
              icon={<PictureOutlined />}
              onClick={() => setIsSidebarOpen(true)}
              aria-label="Open image panel"
              className={styles.iconOnlyOnMobile}
            >
              <span className={styles.actionLabel}>Photo</span>
            </Button>
            <Button size="large" onClick={(e) => { e.currentTarget.blur(); handleCreateShelfClick(); }}>
              <PlusOutlined /> Shelf
            </Button>
            <Button type="primary" size="large" onClick={(e) => { e.currentTarget.blur(); handleCreateItemClick(); }}>
              <PlusOutlined /> Item
            </Button>
          </div>
        </header>

        {shelfsData.length === 0 ? (
          <div className={styles.stateBox}>
            <Empty description={<span className={styles.stateText}>Your wardrobe is empty. Start by creating a shelf.</span>}>
              <Button type="primary" onClick={handleCreateShelfClick}>Create shelf</Button>
            </Empty>
          </div>
        ) : (
          <main className={styles.gridContainer}>
            {shelfsData.map((shelf) => (
              <Shelf key={shelf.id} shelf={shelf} setSelectedShelf={setSelectedShelf} setName={setNewName} setIsModalVisible={setIsModalVisible} />
            ))}
          </main>
        )}

        {isDragging && (
          <DeleteZone id="delete-zone" />
        )}
      </div>

      {/* Панель із зображенням: на смартфоні майже на весь екран */}
      <Drawer
        open={isSidebarOpen}
        onClose={() => setIsSidebarOpen(false)}
        placement="left"
        width="min(92vw, 360px)"
        title="Image"
      >
        <ImageShow
          value={selectedImage}
          onChange={setSelectedImage}
        />
        <Button
          icon={<CheckSquareFilled />}
          onClick={handleSaveImage}
          disabled={isSaveDisabled}
          type="primary"
          size="large"
          block
          style={{ marginTop: 20 }}
        >
          Зберегти
        </Button>
      </Drawer>

      <EditModal
        isModalVisible={isModalVisible}
        name={newShelfName}
        shelf={selectedShelf}
        onNameChange={setNewName}
        onSave={handleSave}
        onCancel={handleCancel}
        onClose={handleClose}
      />

      {/* Declarative Modal to fix the Ant Design warning */}
      <Modal
        title="Confirm delete shelf"
        open={!!shelfToDelete} // Converts string id to boolean
        onOk={() => {
          if (shelfToDelete) {
            executeDeleteShelf(shelfToDelete);
          }
        }}
        onCancel={() => setShelfToDelete(null)} // Close on cancel
        okText="Yes, delete"
        cancelText="Cancel"
      >
        <p>This shelf contains items. Are you sure you want to delete it?</p>
      </Modal>

    </DndContext>
  );
};

// Допоміжний компонент зони видалення
const DeleteZone = ({ id }: { id: string }) => {
  const { setNodeRef, isOver } = useDroppable({ id });
  return (
    <div 
      ref={setNodeRef} 
      className={`${styles.deleteZone} ${isOver ? styles.deleteZoneActive : ''}`}
    >
      DELETE
    </div>
  );
};

export default ShelfsPage;