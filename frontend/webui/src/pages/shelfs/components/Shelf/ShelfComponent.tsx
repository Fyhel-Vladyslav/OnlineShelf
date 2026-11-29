import React from 'react';
import styles from './ShelfComponent.module.css';
import type { ShelfsDto } from '@/api/shelfs/shelfsApi';
import Item from '@/pages/shelfs/components/Item/ItemComponent';
import { useDraggable, useDroppable } from '@dnd-kit/core';
import { Button } from 'antd';
import { EditOutlined } from '@ant-design/icons';


const Shelf: React.FC<{
  shelf: ShelfsDto;
  setSelectedShelf: (shelf: ShelfsDto | null) => void;
  setName: (name: string) => void;
  setIsModalVisible: (visible: boolean) => void;
}> = ({ shelf, setSelectedShelf, setName, setIsModalVisible }) => {
  // Зробимо полицю такою, що може приймати предмети
  const { setNodeRef: setDroppableRef } = useDroppable({
    id: `shelf-${shelf.id}`,
  });

  // Зробимо полицю такою, що можна тягнути
  const { attributes, listeners, setNodeRef: setDraggableRef, transform, isDragging } = useDraggable({
    id: shelf.id,
    data: { type: 'shelf' }
  });

  const style = transform ? {
    transform: `translate3d(${transform.x}px, ${transform.y}px, 0)`,
  } : undefined;

  return (
    <div 
      ref={setDroppableRef} 
      className={styles.shelfDroppableArea}
    >
      <div 
        ref={setDraggableRef} 
        style={style} 
        className={`${styles.shelfCard} ${isDragging ? styles.shelfDragging : ''}`}
        {...listeners} 
        {...attributes}
      >
        <div className={styles.shelfHeader}>
          <h3 className={styles.shelfTitle} title={shelf.name}>{shelf.name}</h3>
          <span className={styles.shelfCount}>{shelf.items.length}</span>
          <Button
            type="text"
            icon={<EditOutlined />}
            aria-label={`Редагувати полицю ${shelf.name}`}
            onClick={(e) => {
              e.stopPropagation();
              setIsModalVisible(true);
              setSelectedShelf(shelf);
              setName(shelf.name);
            }}
          />
        </div>
        <div className={styles.shelfContent}>
          {shelf.items.length === 0 && <div className={styles.noItems}>Немає речей</div>}
          {shelf.items.map((item) => <Item key={item.id} item={item} />)}
        </div>
      </div>
    </div>
  );
};
export default Shelf;
